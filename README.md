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

All consumers are idempotent, so a redelivered message never double-reserves, double-charges or double-restores.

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

| Variable | Required | Description |
| --- | --- | --- |
| `SQL_SA_PASSWORD` | yes | SQL Server `sa` password (must meet SQL Server complexity rules). |
| `JWT_SECRET_KEY` | yes | JWT signing key, Base64 that decodes to at least 32 bytes (`openssl rand -base64 32`). Shared by every service. |
| `JWT_ISSUER`, `JWT_AUDIENCE` | no | Default `FStore.Identity` / `FStore.Client`. Must be the same everywhere. |
| `RABBITMQ_USER`, `RABBITMQ_PASS` | yes | RabbitMQ broker credentials. |
| `ADMIN_EMAIL`, `ADMIN_PASSWORD` | yes | Admin account created on first start **if it doesn't exist**. Changing the password here later does not update an existing admin. |

Running a service outside Docker? Use `dotnet user-secrets` instead (examples in `.env.example`).

### Accessing the Application

*   **Storefront:** [http://localhost:5173](http://localhost:5173)
*   **API Gateway (OpenAPI):** [http://localhost:5000/openapi](http://localhost:5000/openapi)
*   **RabbitMQ Management:** [http://localhost:15672](http://localhost:15672) (the `RABBITMQ_USER` / `RABBITMQ_PASS` you set in `.env`)
*   **Health:** every API answers `/health/live` and `/health/ready` on its own port (for example `http://localhost:5003/health/ready`). Compose waits for healthy dependencies before starting the gateway.
*   **Traces (optional):** `docker compose --profile observability up -d`, set `OTEL_EXPORTER_OTLP_ENDPOINT=http://seq:5341/ingest/otlp` in `.env`, then open [http://localhost:8081](http://localhost:8081) (Seq).

### Admin Account

To test the admin dashboard and product management, sign in with the `ADMIN_EMAIL` / `ADMIN_PASSWORD` from your `.env`.

## 🧪 Testing

The solution features comprehensive unit and integration test suites. Integration tests use **Testcontainers** to spin up real SQL Server and Redis instances during the test run.

```bash
# Run all backend tests
dotnet test FStore.slnx

# Run frontend tests
cd src/Apps/FStore.Web
npm run test
```

## 🛠️ Technical Decisions

*   **Why YARP over Ocelot?** YARP is Microsoft's modern, high-performance reverse proxy built on .NET, offering better performance and easier configuration than the legacy Ocelot.
*   **Why CQRS and MediatR?** To keep read and write logic strictly separated, ensuring that complex business rules don't bleed into query logic, and allowing for a clean vertical slice architecture.
*   **Why a Choreography Saga?** To avoid a single point of failure (Orchestrator). Each service reacts to events independently, ensuring the system remains highly available and loosely coupled.