# Deployment

FStore runs with Docker Compose on one VPS. CI (`.github/workflows/ci.yml`) builds and tests, and on a push to `master` publishes seven images to GHCR (`catalog-api`, `basket-api`, `order-api`, `identity-api`, `payment-api`, `apigateway`, `web`, prefixed `fstore-`). `docker-compose.prod.yml` runs them.

## Layout

```text
/opt/fstore/
  docker-compose.prod.yml
  .env                  # never committed; start from .env.example
  certs/identity-api.pfx # example location; keep private and never commit
```

Only the web (`WEB_PORT`, 5173) and gateway (`GATEWAY_PORT`, 5000) ports are published. SQL Server, Redis, RabbitMQ and the APIs stay on the internal network. A TLS-terminating proxy sits in front of both.

## Variables that matter at launch

| Variable | Purpose |
| --- | --- |
| `GHCR_OWNER`, `IMAGE_TAG` | Which images to run (`IMAGE_TAG` is a commit SHA or `latest`). |
| `PUBLIC_API_ORIGIN` | The origin the browser calls (`https://api.example.com`). Served to the web app at runtime through `/config.js` and used in the CSP `connect-src`. Required. |
| `IDENTITY_TLS_HOST` | Host name in the Identity certificate SAN; Compose also uses it as the internal network alias. Required. |
| `IDENTITY_TLS_CERT_FILE`, `IDENTITY_TLS_CERT_PASSWORD` | Host path and password for the Identity PFX certificate. Keep the PFX and password private. |
| `CORS_ALLOWED_ORIGINS` | The web origin(s), comma separated, no path (`https://app.example.com`). Required: the gateway refuses to start in Production without a valid list. |
| `TRUSTED_PROXY_NETWORK` | CIDR of the proxy in front of the gateway, so each client gets its own rate-limit bucket. |
| `IMAGE_ORIGINS` | Hosts product images may come from. Feeds the web CSP and Catalog's allow-list. Set it in production (empty keeps `img-src https:`). |
| `JWT_SECRET_KEY`, `SQL_SA_PASSWORD`, `RABBITMQ_*`, `ADMIN_*` | Secrets; see `.env.example`. |

Optional tuning (defaults are fine): `BasketCheckout__PublishTimeoutSeconds` (5), `RefreshTokenCleanup__{Enabled,IntervalMinutes,GraceDays}` (true, 60, 1).

**Same-site rule.** The web origin and the API origin must share a registrable domain (`app.example.com` and `api.example.com`), or the `SameSite=Strict` refresh cookie is never sent and users are signed out on reload.

### Identity internal TLS

Identity terminates TLS in its own ASP.NET Core Kestrel container on port 8443. Compose mounts the PFX at `/https/identity.pfx`; the password comes from `.env`. The HTTP listener on `127.0.0.1:8080` is only for the container readiness probe and is not reachable by other services. Production does not publish port 8443 to the host.

Set `IDENTITY_TLS_HOST` to a host name included in the certificate's SAN and use a certificate chaining to a CA trusted by the .NET runtime images. Compose adds that name as a private Docker-network alias; both Order's `Services__Identity__BaseUrl` and the gateway's Identity cluster address use `https://${IDENTITY_TLS_HOST}:8443`. A DNS-01-issued certificate can be used without publishing Identity externally. Self-signed certificates are not accepted by this setup unless their issuing root is explicitly installed in both Order and gateway containers.

Set `IDENTITY_TLS_CERT_FILE` to the host-side PFX path and `IDENTITY_TLS_CERT_PASSWORD` in the untracked `.env`. Renew the certificate before expiry and replace the PFX before recreating the Identity container. The PFX is mounted read-only and ignored by git under `certs/*.pfx`.

## Deploy, roll back

```bash
docker compose -f docker-compose.prod.yml pull
docker compose -f docker-compose.prod.yml up -d
docker compose -f docker-compose.prod.yml ps        # all healthy
```

Rollback: set `IMAGE_TAG` to the previous commit SHA and run the same two commands. Migrations are additive, so the previous image still works with the newer schema.

## TLS proxy example (Caddy, one option)

```text
app.example.com {
    reverse_proxy 127.0.0.1:5173
}
api.example.com {
    reverse_proxy 127.0.0.1:5000
}
```

Set `TRUSTED_PROXY_NETWORK` to the network the proxy connects from.

## Backups and a restore check

Back up the named volumes: SQL Server data (all four databases), Redis (carts, checkout attempts) and RabbitMQ.

```bash
docker compose -f docker-compose.prod.yml exec catalogdb /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$SQL_SA_PASSWORD" \
  -Q "BACKUP DATABASE FStore_Catalog TO DISK='/var/opt/mssql/backup/catalog.bak'"   # repeat for Identity, Order, Payment
```

Restore check: restore the files into a throw-away compose project, start it, and confirm `/health/ready` is 200 and a known order is readable. Do it before you rely on the backups.

## Stuck checkout attempts

A checkout attempt (`basket:checkout:{userId}` in Redis) stays `InFlight` until Order confirms an order for it. If the event never reaches Order (a message in an `_error` queue, or lost), the user sees "previous checkout is still being confirmed" for a changed cart. Check the Order database for the attempt's `CheckoutId` (`SELECT * FROM Orders WHERE CheckoutId = '...'`) and the `_error` queues. If no order can ever exist, remove the key: `redis-cli DEL basket:checkout:<userId>`.

## Order emails

- Variables in `.env`: `Email__Enabled` (default `false`: messages are only written to the order-api log), `Email__Host`, `Email__Port` (587), `Email__Username`, `Email__Password`, `Email__From`, `Email__UseTls` (true). Compose passes them to `order-api` only. When `Email__Enabled=true` the service refuses to start without a host, a valid port and a valid `From` address, or with a username but no password. SMTP credentials require `Email__UseTls=true`; anonymous relays may use `false`, but an external encrypted tunnel is not accepted as a substitute.
- Order reaches Identity at `Services__Identity__BaseUrl` (`https://${IDENTITY_TLS_HOST}:8443` in both compose files) with a short-lived service token signed with the JWT key. The HTTPS certificate is validated against the runtime trust store and must match `IDENTITY_TLS_HOST`, so rotating `JWT_SECRET_KEY` needs nothing else.
- **SPF and DKIM:** publish both for the domain in `Email__From` with your mail provider, or the messages land in spam. Send one test order to your own address before announcing it.
- Delivery is at-least-once: a rare duplicate email is possible when the relay accepts a message but the service fails before it records it.
- Messages in `order-order-*-email_error` mean the relay or Identity was unavailable for all five attempts. Fix the cause, then move them back (see "Failed messages"). The orders are unaffected. A message for a user without an address is skipped, not queued.

## Failed messages

See the README section "Failed messages". The **Move messages** tab needs the shovel plugin: `rabbitmq-plugins enable rabbitmq_shovel rabbitmq_shovel_management`.

## Manual steps before the first deploy (you do these)

- [ ] Rotate the JWT key (`openssl rand -base64 32` into `JWT_SECRET_KEY`); every session ends.
- [ ] Rotate the SQL `sa` password in `.env` and in SQL Server (`ALTER LOGIN sa WITH PASSWORD = ...`), or recreate a disposable volume.
- [ ] Change the existing admin's password through Identity (`ADMIN_PASSWORD` only applies on first creation).
- [ ] Decide on purging old secrets from git history (`git filter-repo`, force-push, re-clone). Treat them as compromised either way.
- [ ] Set the GitHub repository variable `PUBLIC_API_ORIGIN` before the first push to `master`.
- [ ] Set `CORS_ALLOWED_ORIGINS`, `PUBLIC_API_ORIGIN`, `TRUSTED_PROXY_NETWORK` and `IMAGE_ORIGINS` in the production `.env`.
- [ ] Check for duplicate `PaymentRecords.OrderId` before the unique-index migration: `SELECT OrderId, COUNT(*) FROM PaymentRecords GROUP BY OrderId HAVING COUNT(*) > 1`.
- [ ] **Product ownership (spec 15):** back up the Catalog database before the `AddProductOwnerId` migration reaches it (one nullable column and an index; existing products get `OwnerId = null`, so only an Admin can edit them). Assign existing products to vendors with `PUT /catalog/api/products/{id}/owner`. To make a test vendor before the admin UI exists, add the `Vendor` role in the Identity database (spec 15 section 9 has the SQL) and log in again.
- [ ] **Order emails (optional, spec 12):** choose an SMTP relay, set the `Email__*` variables and `Email__Enabled=true` in the production `.env`, set up SPF and DKIM, and send one test order to your own address. Until then the messages are only logged. Also back up the Order database before the migrations `AddOrderUpdatedAt` and `AddEmailLog` reach it.
