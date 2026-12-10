# FStore

## Overview

FStore is a cloud-native e-commerce platform for real shoppers and store administrators.
Customers browse a product catalog, manage a cart, check out and track their orders.
Admins manage products and categories. The backend is a set of .NET 10 microservices behind a YARP API gateway.
The services talk over RabbitMQ (a choreography saga), and the storefront is a React 19 app.
The app is headed for **production**, deployed with **Docker Compose on a VPS**.
The production-readiness roadmap is in `docs/project-plan.md`.

## Goals

1. A customer can go from browsing to a paid order end to end, with stock reserved and payment processed by events.
2. No user can read or change another user's basket or orders. Prices and stock always come from the server.
3. Messaging is reliable: no lost or duplicated events (transactional outbox, idempotent consumers, retries and dead-lettering).
4. The app is operable in production: no secrets in the repo, health checks, structured logs and distributed tracing.
5. CI builds and tests the whole solution and the frontend on every push, and publishes images only from `master`.

## Core User Flow

1. A visitor browses and searches the catalog without logging in.
2. The visitor registers or logs in. Identity issues a short-lived access token, plus a refresh token in an httpOnly cookie.
3. The customer adds products to the cart. The server sets the price and checks stock against Catalog.
4. The customer checks out with a shipping address. Basket publishes `BasketCheckoutEvent`.
5. Order creates a `Pending` order and publishes `OrderCreatedEvent`.
6. Catalog reserves stock for every item, or none of them:
   - on success it publishes `StockReservedEvent`, and Order moves to `StockReserved` and publishes `OrderConfirmedEvent`;
   - on failure it publishes `StockReservationFailedEvent`, and Order moves to `Cancelled`.
7. Payment charges through `IPaymentGateway` (the mock for now) and publishes `PaymentProcessedEvent`.
8. Order moves to `Paid`, or to `Cancelled` and publishes `OrderCancelledEvent`. On cancellation Catalog releases the stock and Basket restores the cart.
9. The customer sees the order status on the order history and detail pages.

## Features

### Storefront (customer)

- Product list with search, category filter pills, price range and pagination.
- Product detail page and add-to-cart. Products show an image from an optional image URL, with a placeholder when it is missing or fails to load.
- Cart: change quantities, remove items, clear the cart.
- Checkout, a success page, order history, order detail, and cancelling an order the customer owns.
- Register, log in, log out, and a silent session refresh.

### Administration

- Product create, edit and delete (Admin role only), including the product image URL with a live preview.
- Category management (Catalog API).
- Opt-in demo seed (Phase 6): categories and about 20 products with placeholder images for a fresh dev stack. It never runs in Production.
- Admin pages guarded in the UI, with authorisation enforced on the server.

### Platform

- YARP gateway: routing, JWT validation, per-route authorisation policies, CORS and rate limiting on auth endpoints.
- An event-driven checkout saga with compensations: release stock and restore the cart.
- Health endpoints, structured logging (Serilog) and tracing (OpenTelemetry).

## Scope

### In Scope

- The phases in `docs/project-plan.md`:
  1. checkout working end to end;
  2. security;
  3. reliability and shared code;
  4. CI, tests, frontend and docs;
  5. UI upgrade (design system, Catalog product image URL);
  6. seed data, media and launch hardening (demo seed, image host allow-list, no client-priced orders, configurable CORS, retry-safe checkout, refresh-token cleanup, deployment and API docs);
  7. storefront and admin features (admin order management, product gallery and low-stock indicator, sorting and sale price, 404 page and SEO tags, order emails). A real payment provider stays out of scope until you decide.
- Catalog owns stock reservation. There is no separate Inventory service.
- A mock payment provider behind `IPaymentGateway`, designed so a real provider can be swapped in later.
- Docker Compose deployment, a dev compose file and a production compose file.

### Out of Scope

- Integrating a real payment provider (Stripe, VNPay and others): deferred, but the interface is ready for one.
- A separate Inventory service, an orchestrated saga or a state-machine service.
- Kubernetes or a cloud-managed deployment.
- Shipping and fulfilment workflows beyond the `Shipped` and `Delivered` status transitions in the domain.
- Image upload and media storage (products use a pasted image URL; upload needs its own spec), multiple images per product beyond the Phase 7 gallery, reviews, wishlists, coupons and multi-currency pricing.
- Rewriting git history to purge leaked secrets (optional manual step for the user).

## Success Criteria

1. A product list request through the gateway with no token returns `200`.
2. An order checked out by a logged-in customer reaches `Paid`, and Catalog stock goes down by the ordered quantities.
3. An order over $10,000 ends up `Cancelled`, with the stock restored and the cart repopulated.
4. A price sent from the client in a basket request is ignored, and the server price is used.
5. Another user's token gets `403` or `404` on someone else's basket or order.
6. The session survives a page reload through the refresh cookie, and no token sits in `localStorage`.
7. `dotnet test FStore.slnx` and the frontend lint, test and build steps all pass in CI. RabbitMQ has no messages in `_error` queues after the end-to-end run.
8. `git grep` finds no secrets in the working tree.
9. A fresh stack with the demo seed switched on shows about 20 products with images, and `POST /api/orders` with a client price creates nothing (Phase 6).
10. A retried checkout of the same cart never creates a second order, and the gateway's allowed origins come from configuration (Phase 6).
11. An admin can move a `Paid` order to `Shipped` and `Delivered`, and the customer sees the new status (Phase 7).
