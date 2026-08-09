# E-Commerce Platform — Distributed Monorepo Workspace

Welcome to the core repository for the cloud-native, event-driven e-commerce platform. This repository is organized as a unified workspace containing the Next.js frontend application and the ecosystem of .NET 10 microservices powering the platform.

```
.
├── apps/
│   └── frontend/                 # React 19.2 / Next.js 16.2 Web Application
├── services/
│   ├── Identity.API/             # Identity & Access Management (OAuth 2.1 / OIDC)
│   ├── Catalog.API/              # Product Catalog Service (Read-Through Cache)
│   ├── Inventory.API/            # Real-Time Inventory & Reservation Locks
│   ├── Search.API/               # Search & Discovery (OpenSearch Ingestion)
│   ├── Cart.API/                 # Shopping Cart Service (Redis Primary)
│   ├── Pricing.API/              # Pricing & Promotion Evaluation Engine
│   ├── Ordering.API/             # Order Management (Saga Orchestration & Outbox)
│   ├── Payment.API/              # PCI-Isolated Processor Integration
│   ├── Shipping.API/             # Fulfillment & Carrier Integrations
│   └── Notification.API/         # Multi-Channel Delivery (RabbitMQ Worker)
├── deployments/
│   ├── terraform/                # Infrastructure as Code
│   └── helm/                     # Kubernetes Charts
└── README.md                     # Workspace Root (This File)
```

---

## Architecture Overview

The platform uses a highly decoupled **Microservices Architecture** built on a dual-broker event-driven backbone. Services enforce a strict **Database-per-Service** isolation model to prevent cross-domain database coupling.

### Infrastructure & Messaging Backbone
*   **Ingress & Routing:** All client traffic passes through an **API Gateway (YARP / Kong)**, which handles centralized rate limiting, authentication verification, and request routing.
*   **Asynchronous Streaming (Apache Kafka 4.2 - KRaft Mode):** Serves as the high-throughput platform event backbone. Domain state changes (`OrderPlaced`, `InventoryLevelChanged`, etc.) are streamed reliably without ZooKeeper overhead.
*   **Task/Command Queuing (RabbitMQ 4.3):** Manages discrete point-to-point asynchronous workflows (e.g., email rendering, invoice generation) via Khepri-backed resilient queues.
*   **Service Mesh (Istio / Linkerd):** Handles transparent mTLS traffic encryption, telemetry collection, and dynamic traffic shaping across pods.

---

## Technical Stack

| Layer | Technology | Operational Notes |
|---|---|---|
| **Frontend** | React 19.2, Next.js 16.2, TypeScript 7.0, Tailwind CSS | App Router, Turbopack, strict-mode compilation. |
| **Backend Runtimes** | ASP.NET Core 10 / .NET 10 (LTS) | Minimal APIs, EF Core 10 optimization. |
| **Primary Databases** | PostgreSQL 18 | Isolated schemas per service; no cross-db joins. |
| **Caching & Volatile State** | Redis (Latest Stable) | Primary store for Carts; short-lived inventory locks. |
| **Search Engine** | OpenSearch | Read-only search index updated via Kafka consumers. |
| **CI / CD Pipeline** | GitHub Actions + ArgoCD | GitOps-driven delivery tracking state declaratively. |
| **Observability** | OpenTelemetry, Prometheus, Grafana Stack | Loki (Logs), Tempo (Traces), Prometheus (Metrics). |

---

## Reliability & Resiliency Patterns

To guarantee consistency and data integrity across network boundaries, all services implement the following architectural patterns:

*   **Transactional Outbox:** Database writes and event publishing occur atomically within a single local PostgreSQL transaction. An outbox worker sweeps the table to publish messages to Kafka, eliminating the dual-write failure mode.
*   **Saga Orchestration:** Complex multi-service workflows—such as the Checkout path spanning Payments, Inventory, and Shipping—are managed by the `Ordering.API` state machine via compensating transactions.
*   **At-Least-Once Consumption:** All event consumers are explicitly designed to be **idempotent**, deduping incoming payloads by `EventId` via Redis tracking blocks before execution.

---

## Non-Functional Targets

Performance baselines are tracked automatically via synthetic test suites inside the CI pipeline:

*   **API Latency (Read):** p95 < 200ms
*   **API Latency (Checkout Write):** p95 < 500ms
*   **Search Engine Queries:** p95 < 150ms
*   **System Availability:** 99.9% uptime baseline (99.95% for critical payment paths).

---

## Local Development Setup

### Prerequisite Environment
Ensure your machine meets the minimum system tools required before initializing the cluster:
*   Docker Desktop / Finch with `docker-compose` support
*   .NET 10 SDK
*   Node.js 24 (LTS)
*   Kubectl + Helm (if running local k8s contexts)

### Getting Started

1. **Clone and Initialize Environment**
   Clone the repository and copy the sample environment configuration file into place:
   ```bash
   git clone https://github.com/your-org/ecommerce-platform.git
   cd ecommerce-platform
   cp .env.example .env
   ```

2. **Spin Up Shared Infrastructure Stack**
   Boot the backing data stores and event layers via Docker Compose. Wait for health checks to pass before starting services:
   ```bash
   docker compose up -d postgres redis kafka rabbitmq opensearch
   ```

3. **Apply Database Migrations**
   Run the master migration scripts to apply target schemas to your local Postgres container instance:
   ```bash
   dotnet run --project ./tools/DbMigrator/DbMigrator.csproj
   ```

4. **Launch the Services and Frontend**
   Launch the backend microservice cluster alongside the Next.js UI workspace:
   ```bash
   # Start microservices ecosystem
   dotnet run --project ./services/Gateway.YARP/Gateway.YARP.csproj &
   
   # Start the web app frontend
   cd apps/frontend
   npm install
   npm run dev
   ```
