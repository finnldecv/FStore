# 🛒 FStore — Cloud-Native E-Commerce Platform

A production-grade, event-driven microservices e-commerce platform built with **.NET 10**, **React 19**, **Docker**, and **RabbitMQ**. 

FStore demonstrates enterprise-level architectural patterns including Clean Architecture, CQRS, Event-Driven Sagas, and Role-Based Access Control (RBAC).

## 🏗 Architecture

FStore is built using a **Choreography-based Saga** pattern. Services are completely decoupled, own their databases, and communicate asynchronously via a message bus to maintain eventual consistency.

```mermaid
graph TD
    UI[React 19 Frontend] -->|HTTP| GW[YARP API Gateway]
    
    GW -->|/catalog| CAT[Catalog API]
    GW -->|/basket| BAS[Basket API]
    GW -->|/order| ORD[Order API]
    GW -->|/identity| ID[Identity API]
    
    CAT -->|SQL Server| DB1[(Catalog DB)]
    BAS -->|Redis| R[(Basket DB)]
    ORD -->|SQL Server| DB2[(Order DB)]
    ID -->|SQL Server| DB3[(Identity DB)]
    
    CAT -.->|Publish| MQ((RabbitMQ))
    BAS -.->|Publish| MQ
    ORD <-->|Consume/Publish| MQ
    PAY[Payment API] <-->|Consume/Publish| MQ
    PAY -->|SQL Server| DB4[(Payment DB)]
```

### Backend Services

* **API Gateway (YARP):** Single entry point, routing, JWT validation, and CORS handling.
* **Identity Service:** Handles user registration, login, and issues JWT tokens with Role-Based Access Control.
* **Catalog Service:** Manages products and categories, supporting pagination, filtering, and search.
* **Basket Service:** Manages user shopping carts with high-speed caching (Redis).
* **Order Service:** Orchestrates the checkout Saga, manages order state machines, and handles compensations.
* **Payment Service:** Mocks a payment gateway, processing transactions and handling declines via the event bus.

### Core Patterns & Technologies

*   **Architecture:** Clean Architecture, CQRS (MediatR), Vertical Slice (Feature folders).
*   **Messaging:** RabbitMQ with MassTransit (Choreography Saga, Compensating Transactions).
*   **Testing:** xUnit, Testcontainers (real DBs in Docker for integration tests), Respawn, NSubstitute.
*   **DevOps:** Fully containerized (Docker Compose), CI/CD via GitHub Actions.

## 🔄 The Event-Driven Checkout Flow

When a user places an order, the system executes a distributed transaction across multiple microservices:

1. **Basket API** clears the cart and publishes a `BasketCheckoutEvent`.
2. **Order API** consumes the event, creates a `Pending` Order, and publishes `OrderCreatedEvent`.
3. **Catalog API** consumes `OrderCreatedEvent` and reserves stock for all items, all or nothing, then publishes:
    *   `StockReservedEvent` if every item is in stock;
    *   `StockReservationFailedEvent` otherwise. The Order becomes `Cancelled` and no stock changes.
4. **Order API** consumes `StockReservedEvent`, moves the Order to `StockReserved`, and publishes `OrderConfirmedEvent` (ready to charge).
5. **Payment API** consumes `OrderConfirmedEvent`, processes the mock payment (declined above $10,000), and publishes `PaymentProcessedEvent`. It never charges the same order twice.
6. **Order API** consumes the payment result:
    *   If successful, the Order becomes `Paid`.
    *   If declined, the Order becomes `Cancelled`.
7. Every cancellation publishes `OrderCancelledEvent` (with the items). **Catalog** releases the reserved stock, and **Basket** restores the items to the user's cart.

```mermaid
sequenceDiagram
    participant B as Basket
    participant O as Order
    participant C as Catalog
    participant P as Payment

    B->>O: BasketCheckoutEvent (CheckoutId)
    O->>O: create order (Pending)
    O->>C: OrderCreatedEvent
    alt every item in stock
        C->>O: StockReservedEvent
        O->>O: StockReserved
        O->>P: OrderConfirmedEvent (ready to charge)
        alt payment approved
            P->>O: PaymentProcessedEvent (success)
            O->>O: Paid
        else payment declined (over $10,000)
            P->>O: PaymentProcessedEvent (declined)
            O->>O: Cancelled
            O->>C: OrderCancelledEvent (items)
            O->>B: OrderCancelledEvent (items)
            C->>C: release reserved stock
            B->>B: restore the cart
        end
    else not enough stock
        C->>O: StockReservationFailedEvent
        O->>O: Cancelled
        O->>B: OrderCancelledEvent (items)
        B->>B: restore the cart
    end
```

### Order lifecycle and emails

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> StockReserved: stock reserved
    Pending --> Cancelled: stock failure
    StockReserved --> Paid: payment approved
    StockReserved --> Cancelled: payment declined
    Paid --> Shipped: admin ships
    Shipped --> Delivered: admin marks delivered
    Pending --> Cancelled: customer cancels
    StockReserved --> Cancelled: customer cancels
    Paid --> Cancelled: customer cancels (no refund yet)
```

An admin lists orders (filter by status), ships a `Paid` order and marks a `Shipped` order delivered from `/admin/orders`. A wrong or repeated step is a 409. The customer gets an email when the order is paid, shipped, delivered or cancelled (the cancellation email carries the reason). The emails are driven by events and use their own queues, so a broken mail server never changes an order. Delivery is at-least-once: a rare duplicate is possible.

All consumers are idempotent, so a redelivered message never double-reserves, double-charges or double-restores.

## 🔐 Authentication and Sessions

* **Login** (`POST /identity/api/auth/login`) returns `{ accessToken, expiresAt, user }`. The access token is a JWT that lives **15 minutes** and is kept **in memory only** by the frontend (never `localStorage` or `sessionStorage`).
* The same response sets an **httpOnly refresh cookie** scoped to `/identity/api/auth` (`Secure`, `SameSite=Strict`), which JavaScript cannot read.
* On page load the app runs a **silent refresh** (`POST /identity/api/auth/refresh`) to get a new access token from the cookie, showing a spinner meanwhile.
* If an API call returns **401**, the axios interceptor refreshes once and retries the request once. If the refresh fails the user is sent to `/login`.
* **Refresh tokens rotate** on every use. Presenting an already-used token after a 10-second grace period (for parallel tabs) revokes the whole token family (reuse detection).
* **Logout** (`POST /identity/api/auth/logout`) revokes the token and clears the cookie.
* The gateway and every service validate the JWT; the user id always comes from the token's `sub` claim. The frontend's `ProtectedRoute` / `AdminRoute` only improve the UX: `/cart`, `/checkout`, `/orders` need a signed-in user and `/admin/*` needs the `Admin` role.
* The web app and the API must be **same-site** (for example `app.example.com` and `api.example.com`), or the `SameSite=Strict` cookie is never sent.

## 🚀 Quick Start (Run Locally)

You only need **Docker Desktop** installed.

```bash
git clone https://github.com/finnldecv/FStore.git
cd FStore
cp .env.example .env     # then fill in every value (see the table below)
docker compose up -d --build
```

No secret is committed. Compose stops with a clear message if a required variable in `.env` is empty, and every service refuses to start without a valid JWT signing key.

### Configuration (`.env`)

Every variable is documented in [`.env.example`](.env.example). Compose stops if a required one is empty.

| Variable | Required | Description |
| --- | --- | --- |
| `SQL_SA_PASSWORD` | yes | SQL Server `sa` password (must meet SQL Server complexity rules). |
| `JWT_SECRET_KEY` | yes | JWT signing key, Base64 that decodes to at least 32 bytes (`openssl rand -base64 32`). Shared by every service. |
| `JWT_ISSUER`, `JWT_AUDIENCE` | no | Default `FStore.Identity` / `FStore.Client`. Must be the same everywhere. |
| `RABBITMQ_USER`, `RABBITMQ_PASS` | yes | RabbitMQ broker credentials. |
| `ADMIN_EMAIL`, `ADMIN_PASSWORD` | yes | Admin account created on first start **if it doesn't exist**. Changing the password here later does not update an existing admin. |
| `JWT_REFRESH_TOKEN_DAYS` | no | Refresh token lifetime in days (default `7`). |
| `REFRESH_COOKIE_SECURE` | no | Default `true`. Set `false` only for a local plain-HTTP run where the browser refuses the cookie. |
| `RATE_LIMIT_AUTH_PER_MINUTE` | no | Login and register, per client IP (default `10`). |
| `RATE_LIMIT_REFRESH_PER_MINUTE` | no | Refresh, per client IP (default `30`). |
| `RATE_LIMIT_GLOBAL_PER_MINUTE` | no | Everything else, per client IP (default `300`). |
| `CORS_ALLOWED_ORIGINS` | prod | Web origin(s) allowed to call the API, comma separated, no path (`https://app.example.com`). The gateway refuses to start in Production without it; the dev compose defaults to the localhost origins. The web and API origins must be same-site, or the refresh cookie is never sent. |
| `TRUSTED_PROXY_NETWORK` | no | CIDR of the reverse proxy in front of the gateway (for example `172.16.0.0/12`), so `X-Forwarded-For` is trusted and each client gets its own rate-limit bucket. Leave empty when clients connect directly. |
| `PUBLIC_API_ORIGIN` | no locally, **yes in production** | Origin the browser uses to call the gateway (default `http://localhost:5000`). Served to the page at run time as `/config.js` and added to the CSP `connect-src`. |
| `IDENTITY_TLS_HOST` | yes | Identity's internal HTTPS host name, which must match the SAN in its TLS certificate. Compose uses it as a private network alias. |
| `IDENTITY_TLS_CERT_FILE`, `IDENTITY_TLS_CERT_PASSWORD` | yes | Host path and password for Identity's PFX certificate. Keep both out of git; use a certificate trusted by the .NET runtime. |
| `DATABASE_MIGRATE_ON_STARTUP` | no | Apply EF migrations when a service starts (default `true`). |
| `SEED_DEMO_DATA` | no | `true` fills an **empty** catalogue with 4 categories and 20 demo products with images at start-up (dev compose only; Catalog refuses to start with it in Production and never touches an existing catalogue). |
| `SEED_IMAGE_BASE_URL` | no | Where the seeded images are served from (default `http://localhost:5173/images/products`). |
| `IMAGE_ORIGINS` | no, **set it in production** | Hosts product images may come from, as origins separated by spaces or commas (for example `https://images.example.com`). Catalog rejects other hosts when a product is saved, and the web CSP `img-src` allows only these. Empty means any host (`https:`). With the demo seed add the web origin (`http://localhost:5173`). |
| `Email__Enabled` | no | Default `false`: order emails are only written to the order-api log. `true` sends them through SMTP. |
| `Email__Host`, `Email__Port`, `Email__Username`, `Email__Password`, `Email__From`, `Email__UseTls` | when `Email__Enabled=true` | SMTP relay (port default `587`, TLS on) and the sender address. Authenticated SMTP requires `Email__UseTls=true`; external tunnels do not exempt it. Anonymous relays may disable TLS. Set SPF and DKIM for the `From` domain. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | no | OTLP trace endpoint. Empty exports nothing. For the optional Seq container: `http://seq:5341/ingest/otlp`. |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | no | `http/protobuf` for Seq. |
| `GHCR_OWNER` | production only | Lower-case GitHub owner of the `ghcr.io/<owner>/fstore-*` images. |
| `IMAGE_TAG` | production only | Image tag to run: a commit SHA or `latest` (default). |
| `WEB_PORT`, `GATEWAY_PORT` | production only | Host ports of the web container and the gateway (default `5173` / `5000`). |

Running a service outside Docker? Use `dotnet user-secrets` instead (examples in `.env.example`).

### Accessing the Application

*   **Storefront:** [http://localhost:5173](http://localhost:5173)
*   **API Gateway:** [http://localhost:5000](http://localhost:5000) (the browser's single API entry point; routes are `/identity`, `/catalog`, `/basket`, `/order`)
*   **RabbitMQ Management:** [http://localhost:15672](http://localhost:15672) (the `RABBITMQ_USER` / `RABBITMQ_PASS` you set in `.env`)
*   **Health:** every API answers `/health/live` and `/health/ready` on its own port (for example `http://localhost:5003/health/ready`). Compose waits for healthy dependencies before starting the gateway.
*   **Traces (optional):** `docker compose --profile observability up -d`, set `OTEL_EXPORTER_OTLP_ENDPOINT=http://seq:5341/ingest/otlp` in `.env`, then open [http://localhost:8081](http://localhost:8081) (Seq).

### Demo data

A fresh stack has no products. Set `SEED_DEMO_DATA=true` in `.env` before `docker compose up -d --build` to get 4 categories and 20 products with images, including one out of stock, one low on stock, one with no image and one above $10,000 (the mock payment declines it, so you can watch the compensation). The seed runs once, only on an empty catalogue, and publishes no events. The images are generated SVGs in `src/Apps/FStore.Web/public/images/products` (`node scripts/generate-product-images.mjs` rebuilds them).

### Admin Account

To test the admin dashboard and product management, sign in with the `ADMIN_EMAIL` / `ADMIN_PASSWORD` from your `.env`.

## 🚢 Production Deployment

CI publishes one image per service to GHCR on every push to `master` (tags `<commit sha>` and `latest`). `docker-compose.prod.yml` runs those images (no build) and publishes only the web and gateway ports.

1. On the server, copy `docker-compose.prod.yml` and `.env.example` into an empty directory and `cp .env.example .env`.
2. Fill in `.env`: the required variables above, plus `GHCR_OWNER`, `IMAGE_TAG` (a commit SHA, or `latest`) and `PUBLIC_API_ORIGIN` (for example `https://api.example.com`). If the images are private, `docker login ghcr.io` first.
3. Put a **TLS-terminating reverse proxy** in front of `WEB_PORT` and `GATEWAY_PORT`, serve the web app and the API on **same-site** hosts, and set `TRUSTED_PROXY_NETWORK` to the proxy's CIDR. HSTS and the `Secure` refresh cookie only work behind TLS.
4. Start it:

```bash
docker compose -f docker-compose.prod.yml pull
docker compose -f docker-compose.prod.yml up -d
```

5. On first start the admin account is seeded from `ADMIN_EMAIL` / `ADMIN_PASSWORD`. The app stops with a clear message if it cannot seed it. Later changes to `ADMIN_PASSWORD` do not touch an existing admin.
6. **Roll back** by setting `IMAGE_TAG` to an older commit SHA and running the `pull` and `up -d` commands again. EF migrations are never undone automatically, so check that the older version still works with the current schema.

**Secret rotation** (manual): generate a new `JWT_SECRET_KEY` and redeploy (every current session ends); change the SQL `sa` password in `.env` **and** inside SQL Server (`ALTER LOGIN sa WITH PASSWORD = ...`); change the existing admin's password through Identity. Treat any secret that was ever committed to git as compromised.

### Failed messages (`_error` queues)

When a consumer still fails after 5 attempts (exponential back-off), MassTransit moves the message to `<queue>_error`, for example `order-stock-reserved_error`. Validation, not-found, conflict and authorisation errors are never retried and land there directly.

1. Open the RabbitMQ UI ([http://localhost:15672](http://localhost:15672); in production reach it through an SSH tunnel) and look for queues ending in `_error` with messages in **Ready**.
2. In **Get messages** on the queue, read the headers. `MT-Fault-Message` and `MT-Fault-StackTrace` give the cause, `MT-Reason` and `MT-Host-*` say where it failed.
3. Fix the cause (data, a service outage, a bug), then move the messages back: on the queue's **Move messages** tab choose the original queue (the name without `_error`) as the destination and run it. Consumers are idempotent, so a message that was partly processed is safe to replay.
   The **Move messages** tab needs the shovel plugin: `rabbitmq-plugins enable rabbitmq_shovel rabbitmq_shovel_management` (checked against a real broker in spec 10).
4. If a message can never succeed, purge it from the queue after noting what it was.

## 🧪 Testing

The solution has unit and integration test suites. Integration tests use **Testcontainers** to start real SQL Server and Redis instances, so Docker must be running.

```bash
# All backend tests
dotnet test FStore.slnx

# Frontend (lint, tests, build)
cd src/Apps/FStore.Web
npm run lint
npm run test -- --run
npm run build
```

Beyond the per-service tests:

* `FStore.Saga.IntegrationTests` runs the real consumers of Basket, Order, Catalog and Payment on the MassTransit test harness: success to `Paid`, a payment decline, a stock failure and a duplicate checkout.
* `FStore.ApiGateway.IntegrationTests` runs the real gateway against a stub backend: route policies (anonymous, signed-in, admin) and the `429` rate limit.

**CI** (`.github/workflows/ci.yml`) restores, builds and tests the whole solution once in Release, uploads the TRX results as the `test-results` artifact, then runs the frontend lint, tests and build. Pull requests stop there. A push to `master` that passes also builds and pushes the Docker images to GHCR.

## 🛠️ Technical Decisions

*   **Why YARP over Ocelot?** YARP is Microsoft's modern, high-performance reverse proxy built on .NET, offering better performance and easier configuration than the legacy Ocelot.
*   **Why CQRS and MediatR?** To keep read and write logic strictly separated, ensuring that complex business rules don't bleed into query logic, and allowing for a clean vertical slice architecture.
*   **Why a Choreography Saga?** To avoid a single point of failure (Orchestrator). Each service reacts to events independently, ensuring the system remains highly available and loosely coupled.