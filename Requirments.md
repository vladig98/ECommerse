# E-Commerce Platform: Requirements and Learning Path

**Version:** 3.0
**Supersedes:** v2.0 (July 2026)
**Versions checked:** 27 December 2026

## 1. Purpose

This project has two goals, in this order:

1. **Learn backend and platform engineering well enough to defend it in an interview**: concurrency, databases, Kafka, auth, security, resilience, observability, testing, CI/CD, Linux, Kubernetes, cloud and running production.
2. Build a working event-driven e-commerce platform.

When the goals conflict, learning wins. A small system whose failures you can explain is worth more than ten services that only work on the happy path.

v2.0 described a finished platform and listed technologies. v3.0 describes what you must build, in what order, and how you prove that you understood it.

### What changed from v2.0

| Area | v2.0 | v3.0 |
|---|---|---|
| Structure | Target architecture | Ordered milestones with testable requirements |
| Done means | Feature exists | Feature exists, its failure mode was reproduced, and a test proves the fix |
| Services | 10 at launch | 6 required, 4 optional |
| Checkout | Order orchestrates a saga, but Payment and Inventory also react to `OrderPlaced` | Orchestration only: commands over RabbitMQ, events over Kafka |
| Stock reservations | Redis locks | PostgreSQL is authoritative; the Redis lock is an experiment |
| OAuth | "OAuth 2.1" | OAuth 2.0 with RFC 9700; OAuth 2.1 is still a draft |
| Runtime | .NET 10 | .NET 11 |
| Frontend | One Next.js app | React first, then switchable Angular and Vue versions; Next.js is a stretch goal |
| Delivery | Tools listed | Linux, CI/CD, Kubernetes, Terraform and two clouds are required; other clouds and tools are switchable tracks |
| Service mesh, multi-region, agentic commerce | Core scope | Tool lab or stretch goals |

---

## 2. How to work

### Roles

- **You** write all the code, tests, configuration and decision records.
- **Claude** reviews. It points out defects, asks questions and explains concepts. It does not write the implementation unless you change this rule.

### The loop for each requirement

1. **Learn** the listed concepts from primary documentation.
2. **Break it.** Where a requirement says *reproduce*, first make the failure happen with a test or script.
3. **Fix it**, and keep the test.
4. **Explain it** in a short decision record.
5. **Request a review** with one small pull request per requirement or closely related group.

### Definition of done

A requirement is done when all of these are true:

- [ ] The code is merged with green CI.
- [ ] An automated test fails without the change and passes with it.
- [ ] Failure behaviour is defined: timeout, retry, duplicate, crash halfway.
- [ ] Logs, metrics or traces would show the failure in production.
- [ ] No secret or personal data is in Git, logs, events or error responses.
- [ ] You can answer the milestone's interview questions aloud without notes.

### Decision records

Write one per significant decision in `docs/adr/NNNN-title.md`, one page at most: context, options, decision, consequences, and **what would make you change your mind**. These become your interview stories.

### Wording

**MUST** is required. **SHOULD** is expected unless a decision record explains why not. **MAY** is optional.

---

## 3. Technology baseline

Use the latest patch of each line below. "Newest" is limited to stable releases that work together.

### Platform

| Technology | Version | Notes |
|---|---|---|
| .NET, ASP.NET Core, EF Core | **11.0** | C# 15. Standard-term support, but it ends in November 2028, the same as .NET 10 LTS |
| PostgreSQL | **19** | Released 19 November 2026 |
| Apache Kafka | **4.4** | KRaft only; ZooKeeper no longer exists. See the security note below |
| Schema Registry | **Confluent Platform 8.4** | Matches Kafka 4.4 |
| RabbitMQ | **4.4** | Use quorum queues |
| Redis | **8.12** | Valkey 9.2 is an acceptable alternative |
| Elasticsearch / Kibana | **9.6** | Second observability backend (M6), and the optional Search service |
| Kubernetes | **1.37** | 1.38 is newer, but Istio 1.32 supports up to 1.37 |
| Helm / Argo CD | **4.3 / 3.6** | |
| Aspire | **17.0** | Local orchestration and deployment for distributed apps (M9). Formerly .NET Aspire |
| Terraform | **1.17** | OpenTofu 1.13 is an acceptable alternative |
| Terraform providers | **azurerm 5, aws 6, google 8** | |
| Prometheus / Grafana | **3.17 / 13.4** | |
| Loki / Tempo | **3.7 / 3.1** | |
| Node.js | **26 LTS** | Frontend only |
| React / TypeScript / Vite | **19.3 / 7.1 / 8.4** | Main frontend. Other UIs are listed in M11 |

### Main .NET packages

| Package | Version | Notes |
|---|---|---|
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 11.0 | |
| `Confluent.Kafka` and Schema Registry serdes | 2.16 | |
| `RabbitMQ.Client` | 7.3 | |
| `Microsoft.Extensions.Caching.Hybrid` | 11.1 | |
| `Microsoft.Extensions.Http.Resilience` | 11.1 | Built on Polly 8 |
| `OpenIddict.AspNetCore` | 7.10 | OAuth/OIDC server |
| `Yarp.ReverseProxy` | 2.3 | API gateway |
| `OpenTelemetry` | 1.22 | |
| `Testcontainers.*` | 4.17 | |
| `xunit.v3` | 4.0 | |
| `BenchmarkDotNet` | 0.15 | |

### Notes that affect your work

- **Kafka and CVE-2026-114938 ("Java4Shell").** This JDK flaw affects Kafka JVMs on some x86-64 CPUs. Use an image with a fixed JRE. Until you have confirmed one, set `KAFKA_OPTS=-XX:-UseBASE64Intrinsics`, as the Kafka project advises.
- **EF Core 11 split queries.** `AsSplitQuery()` now throws `DbQueryConcurrencyException` when concurrent changes break result correlation. It used to return empty collections silently. Catalog uses split queries, so this applies to you.
- **PostgreSQL major upgrades** need `pg_upgrade`, dump/restore or logical replication. Changing the image tag on an existing volume is not an upgrade.
- **Managed PostgreSQL lags behind.** In December 2026, Azure offers version 19 only as a preview, and Amazon RDS is listed at 18. Test against 18 and 19 in CI, and keep version 19 features optional.
- **OpenAPI.** ASP.NET Core 11 generates OpenAPI 3.2 by default. Reassess the current `Microsoft.OpenApi` 2.7.5 pin.
- **Messaging frameworks are not allowed** in the required milestones. MassTransit or Wolverine would hide the outbox, retry and saga mechanics you are here to learn. MassTransit 9 is also commercially licensed.
- **Kafka share groups** (queue semantics) are production-ready in the broker, but the underlying `librdkafka` client introduced them as a preview. RabbitMQ stays.

---

## 4. Architecture

### Rules

- **A-1** Each service MUST own its data. No shared tables, cross-database joins or cross-service foreign keys.
- **A-2** Services MUST be able to start, deploy and fail independently.
- **A-3** Client traffic MUST enter through the gateway.
- **A-4** Synchronous calls between services MUST be justified in a decision record. Prefer events and local copies of data.
- **A-5** An **event** states a fact in the past tense and has many possible readers: Kafka. A **command** asks one service to act: RabbitMQ.
- **A-6** Payment MUST be the only service that communicates with a payment provider.

### Services

| Service | Tier | Store | Main lesson |
|---|---|---|---|
| **Catalog** | Required, exists | PostgreSQL, Redis | API design, EF Core, caching, outbox |
| **Identity** | Required, started | PostgreSQL | OAuth, OIDC, tokens, passkeys |
| **Inventory** | Required | PostgreSQL | Concurrency, locking, isolation |
| **Ordering** | Required | PostgreSQL | State machines, sagas |
| **Payment** | Required | PostgreSQL | Idempotency, webhooks, unreliable dependencies |
| **Notification** | Required | PostgreSQL | Queues, retries, dead-lettering |
| **Gateway** | Required, no domain logic | Redis (sessions, rate limits) | Routing, rate limiting, browser sessions (BFF) |
| Cart | Optional | Redis | Expiry, data loss trade-offs, merging |
| Search | Optional | Elasticsearch | Projections, rebuilding by replay |
| Pricing | Optional | PostgreSQL | Rules, coupon concurrency |
| Shipping | Optional | PostgreSQL | Third-party integration |

Without Cart, checkout accepts line items directly. Without Shipping, a confirmed order is the end of the flow.

### Diagram

```mermaid
flowchart TB
    WEB["Web UIs: React, Angular, Vue"] --> GW["Gateway and BFF (YARP)"]
    GW --> IDS["Identity"]
    GW --> CAT["Catalog"]
    GW --> INV["Inventory"]
    GW --> ORD["Ordering"]

    ORD -->|commands| MQ[("RabbitMQ")]
    MQ --> INV
    MQ --> PAY["Payment"]
    MQ --> NOTIF["Notification"]

    CAT -->|events| KAFKA[("Kafka")]
    INV -->|events| KAFKA
    PAY -->|events| KAFKA
    ORD -->|events| KAFKA
    KAFKA --> ORD
    KAFKA --> CAT
    KAFKA --> NOTIF
    KAFKA -.-> SRCH["Search (optional)"]

    PAY --> PSP["Payment provider (sandbox)"]
    PSP -->|webhook| GW
    GW -->|webhook route only| PAY
```

Each service has its own database. Redis is used by Catalog, the gateway and the optional Cart.

---

## 5. Starting point

These gaps were found by reading the code in December 2026. They are real defects to learn from, so fix each one in the listed milestone.

| # | Finding | Where | Milestone |
|---|---|---|---|
| 1 | Create, update and delete endpoints allow anonymous callers | `ECommerce.Catalog/Apis` | M2 |
| 2 | Identity has no working token issuer, and the outer `AllowAnonymous()` also covers `/manage` | `ECommerce.Identity` | M2 |
| 3 | Database passwords are committed | `values.yaml`, Identity development settings | M0 |
| 4 | The producer sends no `eventId` header, and the consumer invents a random ID when it is missing, so duplicates are not detected | `KafkaMessageProducer`, `KafkaMessageConsumer` | M4 |
| 5 | A message that cannot be deserialized is logged and skipped, not dead-lettered | `KafkaMessageConsumer.Consume` | M4 |
| 6 | Two replicas run the outbox publisher with no coordination, and its outer `catch` logs nothing | `OutboxPublisherService`, `values.yaml` | M3, M4 |
| 7 | Page size has no upper limit | Catalog list endpoints | M1 |
| 8 | Tests use the EF in-memory provider, which has no real constraints, transactions or locking | `ECommerce.Catalog.Test` | M1 |
| 9 | The chart runs Kafka with ZooKeeper, has no probes or resource limits, and gives databases no persistent storage | `ecommerce-chart` | M0, M9 |
| 10 | The README describes folders, commands and services that do not exist | `README.md` | M0 |

---

## 6. Milestones

Do them in order, with one exception: **M9 can start after M2**, using only Catalog and Identity. Deploying two small services early is easier than deploying seven at the end.

### Tracks: learn one, then switch

Employers use different tools for the same job. For each area, learn the primary tool properly, then swap in an alternative and compare. The application MUST NOT change when you switch.

| Area | Primary | Alternatives | Milestone |
|---|---|---|---|
| Logs and traces | Grafana, Loki, Tempo | Elasticsearch and Kibana | M6 |
| Hosted monitoring | Azure Monitor with Application Insights | CloudWatch, Google Cloud Observability, Datadog | M6 |
| CI | GitHub Actions | Azure Pipelines, GitLab CI, Jenkins | M9 |
| GitOps | Argo CD | Flux | M9 |
| Kubernetes packaging | Helm | Kustomize | M9 |
| Policy as code | Kyverno | OPA with Rego | M8, M9 |
| Cloud | Azure | AWS, Google Cloud | M10 |
| Infrastructure as code | Terraform | OpenTofu, Bicep, Pulumi | M10 |
| Frontend | React | Angular, Vue, Svelte | M11 |

M13 covers the remaining tools as one-day labs. An alternative counts only when the primary is finished. Being able to explain one tool deeply and compare it with a second beats having touched six.

### M0: Foundation

**Learn:** semantic versioning, reproducible builds, containers and images, Git secrets.

- **M0-1** All projects MUST target .NET 11, with the SDK version pinned in `global.json`.
- **M0-2** Package versions MUST be managed centrally in `Directory.Packages.props`.
- **M0-3** Nullable reference types, analyzers and warnings-as-errors MUST be enabled for every project.
- **M0-4** One command MUST start all infrastructure locally with health checks. Kafka runs in KRaft mode.
- **M0-5** Committed secrets MUST be removed and **rotated**. Local secrets use `dotnet user-secrets` or an ignored file.
- **M0-6** CI MUST build and test every service, not only Catalog, and MUST scan for secrets.
- **M0-7** The README MUST describe only what exists.

**Prove it:** a fresh clone reaches a running Catalog API using only the README.

**Interview questions**
- A password was pushed to Git and removed in the next commit. Is it safe now?
- What is the difference between an image and a container? What is a layer?
- Why pin versions, and what does pinning cost you?

---

### M1: APIs, data and testing

**Learn:** HTTP semantics, REST, dependency injection lifetimes, SQL joins and indexes, `EXPLAIN`, transactions, the test pyramid.

**API**
- **M1-1** Errors MUST use Problem Details (RFC 9457), with correct status codes and no internal details.
- **M1-2** All input MUST be validated at the boundary: lengths, ranges and page size.
- **M1-3** Updates MUST require `If-Match`. Return `428` when it is missing and `412` when the version is stale.
- **M1-4** Product listing MUST use keyset pagination. Offset pagination stays only as a benchmark comparison.
- **M1-5** Endpoints MUST be versioned and documented with OpenAPI. CI SHOULD detect breaking changes.

**Data**
- **M1-6** Reproduce an N+1 query, then remove it. Record both query counts.
- **M1-7** Seed at least one million products. For the three most common queries, record `EXPLAIN (ANALYZE, BUFFERS)` before and after indexing.
- **M1-8** Migrations MUST be backward compatible using expand and contract, and run as a separate step rather than from every replica.
- **M1-9** Compare random and version 7 UUID primary keys on insert speed and index size.

**Caching**
- **M1-10** Reproduce a cache stampede without protection, then show how `HybridCache` prevents it within one instance.
- **M1-11** Run two instances and show a stale read from the in-memory layer after an update. Define and document an acceptable staleness limit.
- **M1-12** The API MUST keep serving from PostgreSQL when Redis is down.
- **M1-31** A cache clear MUST NOT get lost when Redis is down, when the app restarts, or when several instances run. Do this after Kafka and the background services. **Known gap:** a clear that fails is only logged, so old values can come back when Redis returns. Also, `RemoveByTagAsync` only clears Redis and the memory of the instance that calls it, so other instances keep the old value for up to 5 minutes, even when Redis is healthy. The plan:
  - Save the tag to clear in a table, in the same transaction as the change, like the outbox does.
  - Every instance polls the table and calls `RemoveByTagAsync` for each new row, which also clears its own memory. If the Redis part fails, it retries that row until it works.
  - No instance may delete a row because it is done with it, since the others still need it. Delete rows by age, for example after an hour.
  - Each poll reads the last minute or so again, because a transaction with a lower ID can commit after one with a higher ID. Clearing a tag twice is harmless.
  - Prove it with two instances on real PostgreSQL and Redis: change an item while Redis is down, restart one instance, bring Redis back, and show that both return the new value.
- **M1-32** A frozen Redis MUST NOT slow requests down for long. **Known gap:** when Redis accepts connections but doesn't answer, each request waits more than 5 seconds. Set `AsyncTimeout` to 500 ms, which brought a read down from 5.7 to 0.7 seconds in a test.
- **M1-33** Redis MUST start empty after a restart: turn off persistence (`--save "" --appendonly no`). In Kubernetes, the Redis pod MUST have a liveness probe that runs `redis-cli ping`, so that a frozen Redis is restarted. The probes of the API MUST NOT check Redis. Explain why restarting an app can't fix something it depends on, and how such a probe takes down every instance at once.

**Testing**
- **M1-13** Database tests MUST use real PostgreSQL through Testcontainers. Remove the in-memory provider.
- **M1-14** Tests MUST cover domain rules (unit), HTTP and database behaviour (integration), and dependency direction (architecture).
- **M1-29** Category moves MUST NOT create a cycle, even when they run at the same moment. **Known gap:** moving A under B while B moves under A can pass `WouldCreateCycleAsync` twice, and versions don't help because each move changes a different row. Reproduce it with an integration test on real PostgreSQL that makes both moves pass the check before either one saves. Then fix it in the repository with a lock or a `SERIALIZABLE` transaction with retry. This is write skew, the same problem as M3-11.
- **M1-30** If attributes get a bulk create endpoint, the same name and value pair twice in one request MUST be rejected with a clear error, and nothing from that request may be saved. Prove it with an integration test on real PostgreSQL. Include `Color: Red` with `COLOR: Red`, because names ignore upper and lower case, and a pair that another request saves at the same moment. A check in code gives the clear error, but only the unique index catches the parallel request.

**.NET and web fundamentals**
- **M1-15** Write down the ASP.NET Core middleware order and why it matters. Move CORS, authentication and exception handling to the wrong place, and record what breaks.
- **M1-16** Reproduce a captive dependency, where a singleton holds a scoped `DbContext`. Fix it, and turn on scope validation.
- **M1-17** Outgoing HTTP calls MUST use `IHttpClientFactory`. Explain the two classic bugs: socket exhaustion from creating many clients, and stale DNS from keeping one forever.
- **M1-18** Show the difference between `IQueryable` and `IEnumerable` by filtering one million rows in the database and then in memory. Compare tracking and no-tracking queries.
- **M1-19** Requests and responses MUST use their own types, never EF entities. Demonstrate over-posting: a client sets a field it should not control.
- **M1-20** Settings MUST use the options pattern and be validated at startup.
- **M1-21** Store times in UTC, and keep the time zone wherever a local time matters. Use `TimeProvider` so that tests control the clock. Test one case across a daylight saving change.
- **M1-22** Use `ETag` and `Cache-Control` so that an unchanged product returns `304`. Explain which responses must never be cached by a shared cache. Compare Gzip and Brotli.
- **M1-23** Push order status to the browser with **SignalR**, and make it work across two instances. Compare WebSockets, Server-Sent Events and polling.
- **M1-24** Accept a product image upload safely: size limit, content check, generated file name, and storage outside the application folder.
- **M1-25** Add PostgreSQL full-text search to products before considering Elasticsearch.
- **M1-26** Soft-delete products with a global query filter. Handle unique constraints and explain the drawbacks.
- **M1-27** Organise one service by layers (Clean Architecture) and one by feature (vertical slices), then compare. Use CQRS only where reads and writes truly differ, and record why.
- **M1-28** SHOULD add a contract test between two services, and run mutation testing (Stryker.NET) on the domain rules to see which tests check nothing.

**Interview questions**
- When does an index make things slower? What is a composite index's column order based on?
- Why does `OFFSET 100000` get slow, and what does keyset pagination give up?
- `PUT` versus `PATCH` versus `POST`: which are idempotent?
- What happens when a singleton depends on a scoped service?
- How do you rename a column with zero downtime?
- Explain each SOLID principle using code from this repository, including one place where following it would make the code worse.
- Aggregate, entity, value object, domain event: what is each, and which do you have?
- Transient, scoped, singleton: when do you use each?
- `IDisposable` and garbage collection: what does each clean up?
- Class, struct, record: when do you use each? How does equality differ?
- `401` or `403`? `400`, `409` or `422`? `502`, `503` or `504`?
- REST, GraphQL, gRPC: when would you choose each?
- When is the repository pattern on top of EF Core useful, and when is it noise?

---

### M2: Authentication and authorization

**Learn:** password hashing, sessions and tokens, JWT structure and validation, asymmetric signing, OAuth 2.0 roles, authorization code flow with PKCE, OIDC, CSRF, XSS, CORS.

**Identity**
- **M2-1** Identity MUST act as an OIDC provider using OpenIddict on top of ASP.NET Core Identity. Do not hand-write a token server.
- **M2-2** Interactive clients MUST use authorization code flow with PKCE. The implicit and password grants MUST be disabled (RFC 9700).
- **M2-3** Service clients MUST use client credentials with narrow scopes.
- **M2-4** Access tokens MUST live for 15 minutes or less. Refresh tokens MUST rotate, and reuse of an old one MUST revoke the whole token family.
- **M2-5** Signing keys MUST be asymmetric, published through JWKS, and rotated without logging users out.
- **M2-6** Users MUST be able to register a passkey and use TOTP as a second factor.
- **M2-7** Passwords SHOULD follow NIST SP 800-63B-4: length over composition rules, and a check against breached passwords.
- **M2-8** Login, registration and reset MUST resist account enumeration and brute force.

**APIs**
- **M2-9** Every endpoint MUST require authentication by default. Anonymous access is an explicit, reviewed exception.
- **M2-10** Each API MUST validate issuer, audience, signature, lifetime and scope itself, even behind the gateway.
- **M2-11** Authorization MUST use named policies, covering roles, scopes and **resource ownership**.
- **M2-12** Security events (login, failure, role change, token reuse) MUST be audit logged without secrets.

**Browser security**
- **M2-13** **CORS:** call the API from a page on another origin. Reproduce a blocked request, a preflight (`OPTIONS`) request and a request with credentials, then allow only the origins you need. Show that `curl` ignores CORS, which proves it protects users in browsers and does not protect your API.
- **M2-14** **Cookies:** explain `Secure`, `HttpOnly`, `SameSite`, `Domain`, `Path` and the `__Host-` prefix. Explain the difference between *same origin* and *same site*, and show which `SameSite` values stop a CSRF attack.
- **M2-15** Reject login return URLs that point to another site. Demonstrate the open redirect first.
- **M2-16** Password reset and email confirmation links MUST be single use and short lived, and MUST NOT leak through logs or the `Referer` header.

**Prove it with tests that attack your own API**
- User A requests user B's order.
- A token with the wrong audience, an expired token, a tampered payload, and `alg: none`.
- A stolen refresh token used after rotation.
- A customer calls an admin endpoint.

**Interview questions**
- Authentication versus authorization? OAuth versus OIDC? ID token versus access token?
- How do you log out a user who holds a valid JWT?
- What attack does PKCE prevent? Where should a browser application keep tokens, and why?
- What is broken object-level authorization, and why can't the gateway fix it?
- A request works in Postman but fails in the browser with a CORS error. Why?
- Why is `Access-Control-Allow-Origin: *` rejected when credentials are sent? Why is echoing back any origin dangerous?
- XSS or CSRF: what does each abuse? Does CORS stop CSRF?

---

### M3: Concurrency

Build **Inventory** here. This is the most important milestone for interviews.

**Learn:** threads versus tasks, the thread pool, race conditions, deadlocks, `async`/`await`, cancellation, ACID, isolation levels, MVCC, optimistic and pessimistic locking.

**Inside one process**
- **M3-1** Reproduce a lost update on a shared counter. Fix it with `Interlocked`, with `Lock`, and with a `Channel<T>` that has one consumer. Benchmark all three.
- **M3-2** Reproduce a deadlock by taking two locks in opposite order, then fix it.
- **M3-3** Reproduce thread pool starvation using sync-over-async under load. Diagnose it with `dotnet-counters` and `dotnet-stack`.
- **M3-4** Build a bounded producer/consumer pipeline with `Channel<T>`, showing backpressure and clean shutdown.
- **M3-5** Every I/O call MUST be asynchronous and accept a `CancellationToken`. Blocking library calls, such as Kafka's `Consume`, need their own thread.
- **M3-6** Compare standard async with .NET 11 Runtime Async (`runtime-async=on`) in one benchmark. Keep it only if you can explain the result.

**Across processes**
- **M3-7** Implement reservation naively as read, check, write. Fire 500 parallel requests at 100 units and **show the overselling**.
- **M3-8** Fix it four ways and compare throughput, latency and failures: atomic conditional `UPDATE`, optimistic concurrency with retry, `SELECT ... FOR UPDATE`, and `SERIALIZABLE` with retry on SQLSTATE `40001`.
- **M3-9** Choose one for production and record why. A database constraint MUST also make negative stock impossible.
- **M3-10** Reproduce a database deadlock using two multi-item orders in opposite item order. Fix it with consistent ordering.
- **M3-11** Demonstrate write skew under `REPEATABLE READ`, and that `SERIALIZABLE` prevents it.
- **M3-12** Reservations MUST expire. Several workers MUST process expiry safely using `FOR UPDATE SKIP LOCKED`.
- **M3-13** Experiment: guard stock with a Redis lock, pause the holder past the lock's expiry, and show two holders. Explain fencing tokens.

**Prove it:** the 500-request test runs in CI against real PostgreSQL with at least two application instances. Reserved plus available always equals total.

**Interview questions**
- Two users buy the last item at the same moment. Walk through what happens.
- Optimistic or pessimistic locking: when does each lose?
- Which anomalies does each isolation level allow? What is PostgreSQL's default?
- Does `async` make code faster? What does `await` do to the thread?
- Why doesn't `lock` help when you run two replicas?

---

### M4: Kafka and event-driven design

**Learn:** the log, partitions, offsets, consumer groups, rebalancing, replication, delivery guarantees, schema evolution, eventual consistency.

**Cluster and producer**
- **M4-1** Run three brokers locally. Topics use replication factor 3 and `min.insync.replicas=2`; automatic topic creation is off.
- **M4-2** Producers MUST use `acks=all` and idempotence. Kill a broker while producing and prove that no acknowledged message is lost.
- **M4-3** Record the partition key and partition count for each topic. Show that ordering holds within a partition and not across them.

**Event contract**
- **M4-4** Every event MUST carry a stable event ID created with the business change, plus type, schema version, time, and correlation and trace IDs.
- **M4-5** Schemas MUST live in Schema Registry with a compatibility mode. CI MUST reject incompatible changes.
- **M4-6** Make one compatible change and attempt one breaking change. Explain why each passed or failed.

**Outbox and consumers**
- **M4-7** Reproduce the dual-write problem by crashing between the database commit and the publish. Then show that the outbox survives it.
- **M4-8** The outbox MUST work with several publisher instances, keep order per aggregate, and expose its backlog and oldest message age as metrics.
- **M4-9** Consumers MUST store the event ID **in the same transaction** as the business change. Deliver one event ten times and prove that it has one effect.
- **M4-10** Offsets MUST be committed only after processing. Crash before and after the database commit and explain both outcomes.
- **M4-11** Separate transient failures (retry with backoff) from permanent ones (dead-letter at once). Messages that cannot be deserialized MUST be dead-lettered with their raw bytes and source offset.
- **M4-12** Provide a tool to inspect and replay dead letters safely.
- **M4-13** Handle out-of-order events: an older stock update MUST NOT overwrite a newer one.

**Operations**
- **M4-14** Reproduce a rebalance under load. Compare the classic protocol with the newer consumer protocol (`GroupProtocol.Consumer`), and test exceeding `max.poll.interval.ms`.
- **M4-15** Reset a consumer group and rebuild a projection by replay, without repeating side effects such as emails.
- **M4-16** Monitor consumer lag and alert on it.

**Interview questions**
- Why can't a group usefully have more consumers than partitions?
- At-most-once, at-least-once, exactly-once: what does Kafka's exactly-once cover, and what does it not?
- How does the outbox work, and why does the consumer still need to be idempotent?
- One bad message blocks a partition. What are your options, and what does each do to ordering?
- Kafka or RabbitMQ for a given case, and why?

---

### M5: Distributed checkout

Build **Ordering**, **Payment** and **Notification**.

**Learn:** state machines, sagas, compensation, idempotency keys, webhooks, RabbitMQ exchanges, acknowledgements and prefetch, CAP and eventual consistency.

**The flow**

1. `POST /api/v1/orders` saves a `Pending` order and returns `202 Accepted` with a status URL.
2. Ordering sends `ReserveStock`; Inventory publishes `StockReserved` or `StockRejected`.
3. Ordering sends `AuthorizePayment`; Payment publishes `PaymentAuthorized` or `PaymentFailed`.
4. On success the order becomes `Confirmed`. On failure Ordering sends `ReleaseStock` and the order becomes `Cancelled`.

**Ordering**
- **M5-1** Order status MUST be an explicit state machine that rejects invalid transitions.
- **M5-2** Saga state MUST be stored and survive a crash at every step.
- **M5-3** Every step MUST have a timeout and a compensation. Compensations MUST be idempotent.
- **M5-4** `POST /orders` MUST accept an `Idempotency-Key`. The same key and body returns the original result; the same key with a different body is rejected.
- **M5-5** Orders MUST store the price and product name at purchase time, calculated on the server. Never trust a client price.
- **M5-6** Money MUST use `decimal` with an explicit currency and rounding rule.

**Payment**
- **M5-7** Use a provider's **sandbox** and its test cards only. Raw card data MUST never reach your services.
- **M5-8** Webhooks MUST have their signature verified, tolerate duplicates and reordering, and return quickly.
- **M5-9** Handle the unknown outcome: the provider call timed out, but the charge may have succeeded. Reconcile before retrying.

**RabbitMQ and Notification**
- **M5-10** Use quorum queues, publisher confirms, manual acknowledgements and a deliberate prefetch value.
- **M5-11** Retries MUST be delayed and limited, then dead-lettered.
- **M5-12** One order confirmation MUST NOT send two emails under normal redelivery. Document the remaining failure window.

**Prove it:** automated tests for stock rejected, payment declined, payment timeout, late payment success after cancellation, duplicate messages, and a crash of each service mid-flow. Each MUST end in a consistent state: no order stuck, stock leaked or customer charged for a cancelled order.

**Interview questions**
- Why not use two-phase commit? Orchestration or choreography?
- What if a compensation fails?
- A customer double-clicks "Pay". List every layer that protects them.
- What does a user see while the system is not yet consistent?

---

### M6: Observability

Do this before resilience: you cannot fix what you cannot see.

**Learn:** logs, metrics and traces, cardinality, sampling, percentiles, SLIs, SLOs and error budgets, incident management.

- **M6-1** All services MUST export traces, metrics and logs through the OpenTelemetry Collector.
- **M6-2** One checkout MUST appear as one trace across HTTP, the outbox, Kafka, RabbitMQ and PostgreSQL. Store trace context with the outbox message.
- **M6-3** Logs MUST be structured, linked to traces, and free of tokens, passwords and personal data.
- **M6-4** Dashboards MUST cover rate, errors and duration per service, plus lag, outbox age, queue depth, pool usage and orders per minute.
- **M6-5** Define SLOs for catalog reads and checkout. Alert on user-visible symptoms, using error budget burn rate.
- **M6-6** Liveness and readiness checks MUST differ. A database outage MUST NOT cause every pod to restart.

**Elastic track**
- **M6-7** Add Elasticsearch and Kibana as a second backend by changing only the Collector configuration. No service code may change.
- **M6-8** Build the same checkout dashboard and alert in Kibana, and find one failed order using KQL or ES|QL.
- **M6-9** Set explicit index mappings and a retention policy using data streams. Reproduce a mapping explosion with uncontrolled dynamic fields, then prevent it.
- **M6-10** Compare Loki and Elasticsearch on the same log volume: disk, memory, query speed and search ability.

**Running production**
- **M6-11** Run an on-call simulation. An alert MUST reach your phone or chat with a severity, an owner and a runbook link, and escalate if nobody acknowledges it. Keep a timeline and record time to detect and time to recover.
- **M6-12** Compare head and tail sampling. Keep every failed or slow trace while storing at most 10% of the rest, and measure the storage saved.
- **M6-13** Record the manual tasks you repeat. Automate the most expensive one and measure the time saved. This is what SRE calls reducing toil.
- **M6-14** Write a one-page capacity plan: current peak, headroom, the first resource to run out, and at what traffic.
- **M6-15** SHOULD send one cloud environment's telemetry to the provider's own monitoring (after M10), again by changing only the Collector. Compare it with Grafana on cost and effort.

**Prove it:** ask Claude to suggest a fault without telling you the expected symptoms. Find the cause using only telemetry, then write a blameless post-mortem.

**Interview questions**
- Why is average latency misleading? Can you average p95 values?
- What happens if you put a user ID in a metric label?
- Checkout is slow. How do you investigate?
- What is an inverted index? How does Loki store logs differently from Elasticsearch?
- What are shards and replicas, and what goes wrong with too many shards?
- You are on call and checkout fails at 03:00. What do you do in the first 15 minutes?
- What makes an alert bad? How do you reduce alert noise?
- SLI, SLO, SLA: what is the difference? What happens when the error budget is spent?

---

### M7: Resilience and performance

**Learn:** timeouts, retries, jitter, circuit breakers, bulkheads, load shedding, graceful degradation, Little's law, garbage collection basics.

- **M7-1** Every remote call MUST have a timeout, and the total MUST fit the caller's deadline.
- **M7-2** Retries MUST be limited, use exponential backoff with jitter, and apply only to transient failures of idempotent operations.
- **M7-3** Reproduce a retry storm with retries at three layers, then fix it by retrying at one.
- **M7-4** Add a circuit breaker and a concurrency limit to the payment provider. Prove that a slow provider cannot take down order lookups.
- **M7-5** The gateway MUST apply rate limits per user and per endpoint class, returning `429` with `Retry-After`. Limits MUST hold across gateway replicas.
- **M7-6** Shutdown MUST stop new work, finish or release current work, and lose no messages.
- **M7-7** Define degraded behaviour for losing Redis, Kafka, RabbitMQ, the payment provider and a database.
- **M7-8** Load test with k6: baseline, stress, spike and soak. Record the hardware and find the **first** bottleneck.
- **M7-9** Profile one hot path, improve it, and report before and after numbers.
- **M7-10** Back up a database, delete it, and restore it to a point in time. Record the data lost and the time taken.

**Prove it:** under steady load, kill a service instance, stop a broker and add 3 seconds of latency to PostgreSQL, one at a time. Predict the result first, then compare.

**Interview questions**
- When does a retry make an outage worse? Why add jitter?
- Circuit breaker, timeout, bulkhead: what does each protect?
- Would raising the connection pool to 1,000 help?
- What are RPO and RTO?

---

### M8: Security and supply chain

**Learn:** threat modelling, OWASP Top 10:2025, least privilege, encryption in transit and at rest, supply chain attacks, SBOMs and signing.

**Application security**
- **M8-1** Write a STRIDE threat model for login and for checkout, including trust boundaries.
- **M8-2** Map each OWASP Top 10:2025 category to a control and a test in this repository, or explain why it does not apply.
- **M8-3** Demonstrate SQL injection, stored XSS, CSRF and SSRF in an isolated local branch that is never deployed. Show the defence for each.
- **M8-4** Set security headers, a strict CORS policy, request size limits and TLS everywhere outside local development.
- **M8-5** Each service MUST have its own least-privilege database user, Kafka ACLs and RabbitMQ permissions.
- **M8-6** Support personal data export and erasure. Explain how erasure works with an immutable event log.

**Supply chain**
- **M8-7** CI MUST run static analysis plus dependency, secret and image scanning, with a written policy for what blocks a merge.
- **M8-8** CI actions MUST be pinned to commit hashes and use minimal permissions.
- **M8-9** Images MUST be minimal, non-root, versioned immutably (never `latest`), signed, and shipped with an SBOM.

**Security operations**
- **M8-10** Run a vulnerability process, not only a scanner. Combine static analysis (SonarQube or CodeQL), dependency and image scanning (Trivy), and a dynamic scan of staging (OWASP ZAP). Define fix deadlines by severity, and exceptions that have an owner and an expiry date.
- **M8-11** Rotate a database password and a TLS certificate under load with zero failed requests. Alert before any certificate expires.
- **M8-12** Detect an attack at runtime: open a shell inside a running container and have Falco raise an alert. Send Kubernetes audit logs to your log store.
- **M8-13** Write one policy in Rego (OPA) that rejects an unsafe Terraform plan, such as a public database.
- **M8-14** Check the cluster against the CIS Kubernetes Benchmark. Fix or justify each failure.
- **M8-15** SHOULD put a web application firewall in front of the gateway using the OWASP Core Rule Set. Block one attack, then tune one false positive.
- **M8-16** Explain in one page what GDPR, PCI DSS, ISO 27001, SOC 2, NIS2 and the EU's DORA regulation each cover, and which would apply to this shop. This DORA is unrelated to the DORA delivery metrics in M9-12.
- **M8-17** MAY run HashiCorp Vault or OpenBao and issue short-lived database credentials.
- **M8-18** Explain and test each security header you set in M8-4: `Strict-Transport-Security`, `Content-Security-Policy`, `X-Content-Type-Options`, `Referrer-Policy`, `Permissions-Policy`, and `frame-ancestors` against clickjacking.
- **M8-19** Replicas MUST share ASP.NET Core Data Protection keys. Reproduce the failure first: log in on one instance and be rejected by the other.
- **M8-20** Order emails SHOULD pass SPF, DKIM and DMARC checks. Explain what each one proves.
- **M8-21** Check the licence of every dependency in CI, and explain why GPL, AGPL and commercial licences matter to a company.

**Interview questions**
- Walk through a threat model you wrote. Which risk did you accept, and why?
- A critical vulnerability appears in a transitive dependency. What do you do in the first hour?
- What does signing an image prove, and what does it not prove?
- Encryption, hashing, encoding: what is the difference?
- SAST, DAST, SCA: what does each find, and what does each miss?
- A cloud key was leaked publicly. What do you do, in order?
- What is zero trust, in practical terms?

---

### M9: CI/CD and Kubernetes

**Learn:** Linux processes, signals and permissions; DNS, TCP and TLS; container internals (namespaces, cgroups, layers); Kubernetes control plane, workloads, services and scheduling; deployment strategies; GitOps.

Use a local cluster (kind or k3d). It is free and enough for this whole milestone.

**Linux, networking and scripting: do this first**

Kubernetes problems are usually Linux or network problems in disguise. Interviewers often start here.

- **M9-1** Run Catalog on a plain Linux virtual machine **without containers**: a systemd service, a non-root user, an nginx reverse proxy with TLS, SSH keys only, and a firewall that closes everything else.
- **M9-2** Configure that machine with **Ansible**. Running the playbook twice MUST change nothing the second time, and a new machine MUST need no manual steps.
- **M9-3** Break the machine in eight ways and diagnose each from the shell: full disk, port already in use, runaway CPU, out-of-memory kill, wrong file permissions, DNS failure, expired certificate, and blocked port. Use tools such as `journalctl`, `ss`, `top`, `df`, `lsof` and `strace`.
- **M9-4** Follow one HTTPS request from name lookup to response using `dig`, `curl -v`, `openssl s_client` and `tcpdump`. Explain every step.
- **M9-5** Write one useful operations script each in **Bash**, **Python** and **PowerShell**, with error handling, a dry-run option, and exit codes a pipeline can trust. Go deepest in Python; the ads ask for it most.
- **M9-6** Practise Git recovery: rebase, resolve a conflict, revert a merge, find a bad commit with `git bisect`, and restore a lost commit from the reflog. Compare trunk-based development with GitFlow in a decision record.

**Pipelines**
- **M9-7** Each pull request MUST build, test and scan only the affected services. Target under 10 minutes, and record what you did to get there.
- **M9-8** Build each image **once** and promote the same digest through every environment. Never rebuild for production.
- **M9-9** Shared pipeline logic MUST live in reusable workflows, not copies per service.
- **M9-10** Protect `main`: required checks, review, and no direct pushes.
- **M9-11** Automate dependency updates with Renovate or Dependabot.
- **M9-12** Measure the four DORA metrics for this repository.

**Kubernetes**
- **M9-13** Write the first deployment as plain YAML and explain every field. Only then convert it to Helm.
- **M9-14** Workloads MUST define probes, resource requests and limits, a disruption budget, a restrictive security context and network policies.
- **M9-15** Expose the platform through the Gateway API, with TLS certificates from cert-manager.
- **M9-16** Stateful systems MUST use persistent storage and SHOULD be run by an operator, such as Strimzi for Kafka and CloudNativePG for PostgreSQL.
- **M9-17** Secrets MUST come from a secret manager through External Secrets. Base64 is encoding, not encryption.
- **M9-18** Access MUST follow least privilege: no default service account and no cluster-admin for workloads.
- **M9-19** Enforce rules at admission with Kyverno: reject unsigned images, `latest` tags and root containers.
- **M9-20** Scale the API on load with HPA, and consumers on lag with KEDA. Explain why partitions cap the benefit.

**Delivery**
- **M9-21** Argo CD MUST deploy from Git with staging and production environments. A rollback MUST be a Git revert, and manual changes MUST be detected.
- **M9-22** Deploy a new version under load with zero failed requests, including one database migration.
- **M9-23** Run a canary with Argo Rollouts that aborts automatically when the error rate rises.

**Alternatives track**
- **M9-24** Migrate one service's pipeline to **Azure Pipelines** as if you were moving a real team: run both side by side, compare the results, switch over, and have a way back. CI migrations are a common project in job ads.
- **M9-25** MAY do the same in GitLab CI or Jenkins, or replace Argo CD with Flux.
- **M9-26** SHOULD rebuild one Helm deployment with Kustomize overlays and compare.
- **M9-27** Deploy Catalog to **IIS**. Details are in the .NET hosting group below.

**Running clusters**
- **M9-28** Create separate RBAC roles for a developer, a pipeline and an on-call engineer. Prove what each **cannot** do. Give each namespace a resource quota.
- **M9-29** Back up the cluster with Velero, delete it, and restore it, including persistent volumes.
- **M9-30** Upgrade the cluster by one minor version under load. Check for removed APIs first, and explain the order of control plane and nodes.
- **M9-31** Separate deployment from release: ship a feature switched off, then turn it on for some users with a feature flag. Remove the flag afterwards.
- **M9-32** SHOULD build a three-node cluster with `kubeadm` on virtual machines and explain what a managed service does for you. Install the network plugin yourself (Cilium or Calico).
- **M9-33** SHOULD run a private registry (Harbor) and a self-hosted CI runner. Explain why a runner on a public repository is dangerous.
- **M9-34** MAY write a small Kubernetes operator with its own custom resource, in Go or with KubeOps in .NET.

**.NET hosting: Kestrel, IIS, Windows services and Aspire**

Kestrel is the web server inside every ASP.NET Core app. IIS and nginx are servers that can sit in front of it. Aspire is different: it starts and connects all your services for development, and can generate deployment files. It does not replace Kubernetes, which keeps the services running in production.

- **M9-35** **Kestrel:** configure endpoints, HTTPS certificates, HTTP/2 and HTTP/3, request size limits, connection limits and timeouts. Send a slow request attack to a local instance and show which limit stops it.
- **M9-36** **Behind a proxy:** configure forwarded headers so the app sees the real client address and scheme. Show what breaks without them, and why trusting them from anyone is a vulnerability.
- **M9-37** **IIS (for M9-27):** install the .NET Hosting Bundle, create a site and an application pool with its own identity, and add an HTTPS binding. IIS is an optional feature of Windows 11 Pro, so no server licence is needed to practise.
- **M9-38** Compare IIS **in-process** and **out-of-process** hosting: draw the request path of each and benchmark both.
- **M9-39** Break IIS and fix it: a missing Hosting Bundle (`500.19`), an app that fails at startup (`500.30`), a stopped pool (`503`), missing folder permissions, and a locked file during deployment. Use the Event Viewer, stdout logs and IIS logs.
- **M9-40** Show how pool recycling and idle timeout affect a background service such as the outbox publisher. Explain why such work belongs elsewhere.
- **M9-41** Automate the IIS deployment in PowerShell from a pipeline, including a health check and a rollback.
- **M9-42** Run one worker as a **Windows Service** and as a systemd service from the same code. Prove that both shut down cleanly.
- **M9-43** **Aspire:** after your own Compose setup from M0-4 works, model the whole system in an AppHost with service discovery, health checks and the dashboard. Compare it with Compose.
- **M9-44** Generate Helm charts from Aspire and compare them with the chart you wrote. List what is missing for production.
- **M9-45** Read the overview of **Azure Service Fabric**, Microsoft's older orchestrator, and explain in one page how it differs from Kubernetes and Aspire.
- **M9-46** Write a decision table for hosting one .NET API: IIS, Windows Service, Linux with nginx, App Service, Container Apps and AKS. Cover cost, scaling, deployment and who patches the server.

**Prove it:** break the cluster in eight ways and fix each using `kubectl` and telemetry only: `CrashLoopBackOff`, `ImagePullBackOff`, `OOMKilled`, an unschedulable pod, a wrong service selector, a failing readiness probe, a blocking network policy, and a DNS failure. Write a short runbook for each.

**Interview questions**
- What happens, step by step, when you run `kubectl apply` for a Deployment?
- What does a memory limit do compared with a CPU limit?
- Deployment, StatefulSet, DaemonSet, Job: when do you use each?
- Rolling, blue-green, canary: what does each cost?
- How do you deploy a breaking schema change?
- What is the difference between continuous delivery and continuous deployment?
- When would you advise a team **not** to use Kubernetes?
- What happens between typing a URL and seeing the page?
- A Linux server is slow. Which commands do you run first, and what does each tell you?
- What do load average, zombie processes, inodes and file descriptors mean?
- A pod can reach another pod by IP but not by name. Where do you look?
- What are etcd, the scheduler, the controller manager and the kubelet responsible for?
- Your pipeline takes 40 minutes. How do you make it faster?
- Merge or rebase? Trunk-based or GitFlow?
- Ansible or Terraform: which job belongs to which?
- What is Kestrel, and when does it need a reverse proxy?
- IIS in-process or out-of-process: what changes?
- An IIS site returns `503`, and another returns `500.30`. Where do you look for each?
- What does an application pool isolate? What happens when it recycles?
- Aspire, Docker Compose, Kubernetes: what is each one for?

---

### M10: Cloud and infrastructure as code

**Learn:** regions and zones, virtual networks, subnets and CIDR, routing, load balancers, cloud IAM, managed versus self-hosted services, Terraform state, cost management.

#### Order

1. **Azure** is required. It is the usual pairing with .NET.
2. **AWS** is required after Azure, at reduced scope: network, cluster, database, registry and secrets.
3. **Google Cloud** is optional.

Swap the order if the jobs you want ask for something else. Check local listings before you start.

| Need | Azure | AWS | Google Cloud |
|---|---|---|---|
| Kubernetes | AKS | EKS | GKE |
| PostgreSQL | Database for PostgreSQL | RDS | Cloud SQL |
| Images | Container Registry | ECR | Artifact Registry |
| Secrets | Key Vault | Secrets Manager | Secret Manager |
| Object storage | Blob Storage | S3 | Cloud Storage |
| Workload identity | Entra Workload ID | EKS Pod Identity | Workload Identity Federation |
| Queue | Service Bus | SQS and SNS | Pub/Sub |
| Containers without a cluster | Container Apps | ECS on Fargate | Cloud Run |
| Functions | Functions | Lambda | Cloud Run functions |

#### Cost safety: do this first

- **M10-1** Before creating anything else, set up MFA, a budget and cost alerts. An alert does **not** stop spending.
- **M10-2** Every environment MUST be created and destroyed with one command. Destroy it after each session, then check the bill for leftovers.
- **M10-3** Pull requests that change infrastructure MUST show an estimated cost difference.

Clusters, load balancers, NAT gateways, managed databases and log ingestion cost money even when idle. Check current prices and free tiers yourself first. Run Kafka and RabbitMQ inside the cluster rather than paying for managed versions.

#### Terraform

- **M10-4** All cloud resources MUST be defined in Terraform. No console changes except in experiments you delete.
- **M10-5** State MUST be remote, encrypted, locked and separate per environment. Treat it as a secret, because it can contain them.
- **M10-6** Split reusable modules from environment configuration. Modules MUST have pinned versions, tests and a clear interface.
- **M10-7** CI MUST run formatting, validation, linting and security checks, then post the plan for review. Apply only the reviewed plan.
- **M10-8** Reproduce and fix each of these: drift from a console change, a lost state lock, importing an existing resource, and renaming a resource without recreating it.
- **M10-9** Prevent accidental deletion of databases in long-lived environments.

#### Cloud platform

- **M10-10** CI MUST authenticate with short-lived OIDC credentials. No cloud keys may be stored in GitHub.
- **M10-11** Pods MUST reach cloud services through workload identity, not stored credentials.
- **M10-12** Databases and nodes MUST be on private networks. Draw the network and explain every allowed path.
- **M10-13** Spread workloads across zones, and test losing one node pool or zone.
- **M10-14** Restore the database into a new environment from backup, using only Terraform, Argo CD and a runbook. Record RPO and RTO.
- **M10-15** Run Catalog once **without** Kubernetes, on Container Apps, Fargate or Cloud Run. Compare cost, effort and limits.
- **M10-16** Build one event-triggered function, such as resizing an uploaded product image. Measure its cold start.

#### The cloud toggle

- **M10-17** Application code and base manifests MUST be the same on every cloud. Differences belong only in Terraform modules and environment overlays.
- **M10-18** Switching clouds MUST mean choosing another environment directory, then running the same pipeline and the same smoke tests.
- **M10-19** Run **one cloud at a time**. Do not build an active multi-cloud system, which adds cost and complexity without teaching the basics better.
- **M10-20** MAY rewrite one module in OpenTofu, Bicep or Pulumi and compare.

#### Working like a larger company

- **M10-21** Build a small **landing zone**: separate subscriptions or accounts for shared services and workloads, a hub-and-spoke network, private DNS, central logging, and policies that block public databases and untagged resources. Some parts, such as a managed firewall, are expensive, so design those on paper only.
- **M10-22** Practise cost management (FinOps): tag everything, report cost per service, find unused resources automatically, and resize one oversized resource using metrics. Explain reserved capacity, savings plans and spot instances.
- **M10-23** Run one service on **Azure App Service** with deployment slots, managed identity and Key Vault references. Many Azure and .NET teams run this instead of Kubernetes.
- **M10-24** Write a migration plan for moving this platform from a company's own servers to the cloud: what to rehost, replatform or rewrite, how data moves, the cutover, and the way back. Rehearse the database move with less than five minutes of write downtime.
- **M10-25** Build a **paved road**: one template that takes a new service from an empty repository to staging, with pipeline, dashboard, alerts and security defaults included. Target under 30 minutes, and time it. This is the core idea of platform engineering.
- **M10-26** Give an AI agent one operations task, such as diagnosing failed pipelines. It MUST have read-only access, propose changes through pull requests, and leave an audit trail. Record where it was wrong. Unlike the rest of this project, the agent's output is the experiment here.
- **M10-27** Read a Bicep file and a CloudFormation template and explain them line by line. You will meet both even if you write Terraform.

**Prove it:** from an empty subscription or account, one pipeline creates the environment, deploys the platform, passes the checkout smoke test and destroys everything. Repeat on the second cloud, then write a comparison covering setup effort, identity, networking and cost.

**Interview questions**
- What is in Terraform state, and what happens if you lose it or two people apply at once?
- Security group versus network ACL? Public versus private subnet?
- How does a pod get permission to read a secret without a password?
- Managed database or your own in Kubernetes: what decides it?
- The cloud bill doubled this month. How do you investigate?
- How would you design for the loss of a zone? Of a region?
- What is a landing zone, and what problem does it solve?
- Private endpoint, service endpoint, VPN, peering: what does each connect?
- A Terraform apply failed halfway. What state are you in, and what now?
- How do you structure Terraform for ten teams and three environments?
- When is App Service or Fargate a better choice than Kubernetes?
- How would you move a live database to the cloud with almost no downtime?

---

### M11: Frontend

Build one storefront in **React** and finish it. Then rebuild it in Angular and Vue against the same API, and add a toggle that switches between them. The comparison is the lesson: the API, design and tests stay fixed, so only the framework changes.

**Learn:** the browser event loop, rendering and reconciliation, component state versus server state, TypeScript narrowing and generics, client-side and server-side rendering, accessibility, Core Web Vitals.

#### Order and value

| Order | UI | Status | Why |
|---|---|---|---|
| 1 | **React 19.3** | Required | The most widely used, with the largest ecosystem |
| 2 | **Angular 22.3** | Required after React | Common in companies that use .NET; opinionated, with dependency injection and signals |
| 3 | **Vue 3.5** | Optional | Popular and approachable; fine-grained reactivity |
| 4 | **Svelte 5** | Optional, small build | A compiler does most of the framework's work, so little runtime code ships. Fewer jobs, but a useful contrast |

Do not start a UI until the previous one passes the shared tests. One complete UI is worth more than four partial ones.

#### React stack

| Need | Use |
|---|---|
| Build | Vite 8.4 |
| Language | TypeScript 7.1, strict |
| Server state | TanStack Query 5 |
| Routing | TanStack Router 1, with typed routes and search parameters |
| Tables (admin product list) | TanStack Table 9, plus TanStack Virtual 3 for long lists |
| Forms and validation | TanStack Form 1 and Zod 4 |
| Styling and components | Tailwind CSS 4.3 and shadcn/ui |
| Client state | React state first; Zustand 5 only when state is truly shared |
| Tests | Vitest 5, Testing Library, MSW 3 |

For the other UIs, learn the native tools first:

- **Angular:** its own router and forms, signals, and NgRx SignalStore if needed. The TanStack Query adapter for Angular is still published as experimental.
- **Vue:** Vue Router 5, Pinia 4 and TanStack Query for Vue.
- **Svelte:** SvelteKit 3.

#### Requirements for every UI

- **M11-1** Build product list with filters, product detail, checkout, order status, and login. React also gets an admin product table.
- **M11-2** The gateway MUST act as the backend-for-frontend. Tokens stay on the server, and the browser holds only a `Secure`, `HttpOnly`, `SameSite` cookie. Add CSRF protection.
- **M11-3** API types MUST be generated from the OpenAPI document, never written by hand. CI MUST fail when they are out of date.
- **M11-4** Server data MUST live in the server-state library, not be copied into a global store. Filters and paging MUST live in the URL.
- **M11-5** Show loading, empty, failed, stale and pending states honestly. Checkout MUST be safe to refresh or double-click.
- **M11-6** Reproduce a request race where a slow old search overwrites a newer one, then fix it with cancellation.
- **M11-7** Use one optimistic update, including its rollback when the server rejects it.
- **M11-8** Meet WCAG 2.2 AA, including full keyboard use. Run automated accessibility checks in CI.
- **M11-9** Set a JavaScript size budget and Core Web Vitals targets, enforced in CI. Largest Contentful Paint MUST be under 2.5 s.
- **M11-10** Set a Content Security Policy without `unsafe-inline` scripts.

#### The UI toggle

- **M11-11** Each UI MUST be a separate application with its own dependencies, build and route prefix, such as `/react` and `/angular`. Do not load several frameworks into one page.
- **M11-12** Switching MUST keep the user logged in and open the same page in the other UI. All UIs MUST therefore use the same paths and query parameters after the prefix.
- **M11-13** The choice MUST be remembered in a cookie that contains no personal data.
- **M11-14** Shared code is limited to the API contract, design tokens and tests. Do not build shared cross-framework components.
- **M11-15** **One Playwright suite MUST run unchanged against every UI**, using accessible roles and labels rather than framework-specific selectors.

**Version constraint:** Angular 22 requires TypeScript 6.0, while the React app uses 7.1. Some tools also lag behind: `typescript-eslint` supports versions below 6.1, and `openapi-typescript` declares 5.x. Isolate those tools in their own package instead of forcing one version everywhere.

**Prove it:** write a comparison of the UIs you built, covering bundle size, load time, lines of code, how reactivity works, and what was hardest. Use measurements, not preferences.

**Interview questions**
- What causes a React component to re-render? When does memoization help?
- Why is server state different from client state? What does TanStack Query do that `useEffect` with `fetch` does not?
- How do React's rendering, signals and Svelte's compiled reactivity differ?
- Client-side rendering, server-side rendering, static generation: when would you use each?
- Why not keep an access token in `localStorage`?

---

### M12: Stretch goals

Choose based on the jobs you are applying for.

- Build Cart, Search, Pricing or Shipping.
- Rebuild the public product pages with server rendering in Next.js 16.5 or TanStack Start, including schema.org structured data. Compare load time and SEO with the Vite app.
- Rebuild one flow with Wolverine and record what it handles for you.
- Add a read replica and handle read-your-own-writes, including PostgreSQL 19's `WAIT` command.
- Add gRPC to one internal call and compare it with REST.
- Set up a second region and practise failing over to it.
- Partition a large table, then explain when sharding would be needed.
- Expose the catalog to AI agents through an MCP server with read-only access.

---

### M13: Tool labs

Every other tool named in the job ads, each as a short hands-on lab. The goal is an honest "I have used it, and here is how it compares", not expertise. Start after M10, because the comparisons only make sense once you know the primary tools.

**Rules for every lab**
- Limit each lab to one day. Stop when it is over, finished or not.
- Do the same small task with it that you already solved with your primary tool.
- Write half a page in `docs/labs/`: what it does, what you built, what was better, what was worse, and when a company would choose it.
- Use fake data only. Prefer the free edition or a local install. Before a trial, check the price, whether it needs a card, and when it ends. Delete the account or resources afterwards.
- Never describe a one-day lab as professional experience on your CV.

**Kubernetes platforms and virtual machines**
- **M13-1** **OpenShift:** run OpenShift Local and deploy Catalog. Find out why its default security rules reject images that run as root. It needs a lot of memory.
- **M13-2** **Rancher:** import your local cluster and manage access and an app through it.
- **M13-3** **Istio:** add mutual TLS between two services and split traffic between two versions.
- **M13-4** **Proxmox:** create virtual machines from a template, take a snapshot, and restore it. Use a spare or nested machine.
- **M13-5** **VMware and OpenStack:** run DevStack in a disposable virtual machine and start one instance. For VMware, read the vSphere concepts and map each to Proxmox and OpenStack.
- **M13-6** **Packer:** build a machine image with Catalog's runtime installed. Compare it with configuring machines through Ansible.
- **M13-7** **Cloud Foundry:** reading only, since its local Kubernetes version (Korifi) was archived in 2026. Compare `cf push` with App Service and Cloud Run.

**CI/CD and configuration**
- **M13-8** **GitLab CI:** pipeline with a cached build, tests and an image push.
- **M13-9** **Jenkins:** a declarative `Jenkinsfile`, a separate agent, and one shared library function.
- **M13-10** **TeamCity:** the same pipeline in the free Professional edition, with settings stored as code.
- **M13-11** **Octopus Deploy:** promote one release through three environments, including the IIS site from M9.
- **M13-12** **CircleCI and Bitbucket Pipelines:** the same build in both, in one lab.
- **M13-13** **Flux:** replace Argo CD for one application and repeat the drift test.
- **M13-14** **Puppet, Chef and Salt:** repeat one part of the Ansible playbook in Puppet (OpenVox is the community build). Read one Chef recipe and one Salt state.
- **M13-15** **Pulumi, OpenTofu and CloudFormation:** rebuild one Terraform module in each.

**Monitoring and on-call**
- **M13-16** **Datadog:** send traces through the Collector during a trial, build one dashboard and one alert, and estimate the monthly price for this platform.
- **M13-17** **New Relic and Dynatrace:** the same task in both, then compare automatic discovery with your manual setup.
- **M13-18** **Splunk:** load one day of logs and find a failed order with SPL. Write the same search in KQL and LogQL.
- **M13-19** **Zabbix and Nagios:** monitor the Linux machine from M9-1 with both. Compare host checks with Prometheus metrics.
- **M13-20** **PagerDuty:** connect your alerts to a schedule with escalation. Opsgenie is no longer sold and shuts down in December 2027, so only know its name and that companies are migrating away.
- **M13-21** **ServiceNow and ITIL:** use a developer instance to open an incident, a problem and a change request. Explain the difference between the three.

**Security and edge**
- **M13-22** **Cloudflare:** put a test domain behind it with DNS, caching, a firewall rule and rate limiting.
- **M13-23** **SIEM:** run Wazuh, forward audit and login logs, and write one detection rule. Compare it with Microsoft Sentinel.
- **M13-24** **Cloud posture:** scan a cloud account with Prowler and fix three findings. Explain what Wiz and Prisma Cloud add.
- **M13-25** **Okta or Entra ID:** sign in to an internal tool with single sign-on, and explain SAML, OIDC and SCIM.
- **M13-26** **API gateways:** put Azure API Management or Kong in front of one API and compare it with YARP.

**Data and machine learning platforms**
- **M13-27** **Airflow:** schedule a daily sales report with retries and a backfill.
- **M13-28** **Spark and Databricks:** compute the same report from order events in Databricks Free Edition.
- **M13-29** **Snowflake or BigQuery:** load the events and compare cost and speed with PostgreSQL.
- **M13-30** **Flink:** detect suspicious order patterns from Kafka using event time and watermarks.
- **M13-31** **MLflow and model serving:** track one small model, serve it on Kubernetes, and explain how GPU scheduling would change the setup.

**Platform tools**
- **M13-32** **Backstage:** register your services in a catalog and publish the paved road template from M10-25.
- **M13-33** **Crossplane:** offer a database as a Kubernetes resource and compare it with a Terraform module.
- **M13-34** **Chaos Mesh:** automate two of the faults from M7.
- **M13-35** **Debezium:** replace the polling outbox in one service and compare.

**Also complete** the optional items elsewhere: M8-17 (Vault), M9-34 (operator) and M10-20 (Bicep or another tool).

**Prove it:** pick any lab at random and explain the tool in two minutes, including one thing it does better than your primary choice.

**Interview questions**
- You know tool A, but we use tool B. How would you get productive in the first two weeks?
- Which of these tools would you remove from a company that runs all of them?
- When is a paid monitoring product cheaper than running your own?

---

## 7. Non-functional targets

Measure on your own machine and record the hardware and data size. A missed target with a clear explanation is a good result; an unmeasured claim is not.

| Metric | Target |
|---|---|
| Catalog read, p95 | < 200 ms with one million products |
| Order accepted (`202`), p95 | < 500 ms |
| Order reaches a final state, p95 | < 10 s with a healthy provider |
| Event lag under normal load | < 5 s |
| Oversold units | **0**, always |
| Duplicate charges | **0**, always |
| Acknowledged orders lost when one instance or broker fails | **0** |
| Availability SLO | 99.9% (practice error budgets with it) |

---

## 8. Interview preparation

Keep a file per milestone in `docs/interview/`:

1. **Your answers** to its questions, in your own words.
2. **One story**: situation, what failed, how you found it, what you chose, the measured result.
3. **One trade-off** you would now decide differently.

After M5, practise explaining the whole system in 5 and 20 minutes, starting from requirements rather than technologies. Then redesign it aloud for 100 times the traffic.

Also practise these system design topics, which the project only touches: load balancing algorithms, CDNs, consistent hashing, sharding, read replicas, CAP and PACELC, unique ID generation, rate limiter algorithms (token bucket, sliding window), and estimating traffic and storage. Classic exercises are a URL shortener, a chat, a news feed and a ticket shop.

Expect non-technical questions too: a conflict with a colleague, a mistake you made, disagreeing with a decision, and how you handle a deadline you cannot meet. Prepare one true story for each.

This project does **not** cover algorithm and data structure interviews. Practise those separately.

### What DevOps job ads ask for

Two samples of Bulgarian and remote job ads, taken in December 2026. The first is 103 .NET-focused ads. The second is 39 ads from dev.bg's DevOps category, which is not the whole category. Each number is the share of ads that mention the skill at least once.

| Skill | .NET ads | DevOps ads | Covered in |
|---|---|---|---|
| CI/CD | 44% | 67% | M9 |
| Kubernetes | 20% | 67% | M9 |
| Monitoring and observability | 30% | 67% | M6 |
| Infrastructure as code (any tool) | 10% | 59% | M10 |
| Azure | 36% | 51% | M10 |
| Python | 26% | 51% | M9-5 |
| Terraform | 6% | 49% | M10 |
| Docker and containers | 34% | 46% | M0, M9 |
| AWS | 22% | 41% | M10 |
| Bash | 4% | 36% | M9-5 |
| Google Cloud | 13% | 33% | M10 |
| Networking | 13% | 33% | M9, M10 |
| Incidents and on-call | 14% | 33% | M6-11 |
| Access control (IAM, RBAC) | 7% | 33% | M9-28, M10 |
| Platform engineering | 6% | 28% | M10-25 |
| Backup and disaster recovery | 2% | 26% | M7-10, M9-29, M10-14 |
| AI coding tools | 29% | 26% | M10-26 |
| Go | 10% | 23% | M9-34 |
| Cost management | 5% | 18% | M10-22 |
| Linux by name | 4% | 18% | M9-1 to M9-4 |
| Ansible | 1% | 15% | M9-2 |

The samples are small and local, so treat differences of a few points as noise. Low numbers can also mislead: few ads name Linux because they assume it.

If time is short, prioritise CI/CD, Kubernetes, observability, Terraform, one cloud, Linux with networking, and Python.

### Certifications

Optional. They help pass recruiter filters, but do not replace the project. Study for one only after its milestone:

- **After M9:** CKAD or CKA (hands-on Kubernetes exams).
- **After M10:** one cloud certification for the cloud you target, then HashiCorp Terraform Associate.
- **For DevOps roles on Azure:** ads still ask for AZ-400, but Microsoft retires it on 1 February 2027. Its successor, Agentic DevOps Engineer Expert (exam AZ-401), was in beta when it was announced, so prepare for that one.

Exams are renamed and retired often, so check the provider's page before paying.

### DevOps questions that cross milestones

- Describe your pipeline from commit to production. Where can it fail, and who finds out?
- Tell me about an outage you caused or fixed. (Use a real one from your post-mortems.)
- What does DevOps mean beyond tools? How does it differ from SRE and platform engineering?
- Developers want to deploy on Friday evening. What do you say?
- You join a team that deploys by hand once a month. What do you change first, and why?
- Design the infrastructure for this shop: 10,000 users, then 10 million.
- What would you **not** automate?

### Asking for a review

Include the requirement IDs, what you expected to break, the test that proves the fix, and what you are unsure about. Useful requests:

- "Review M3-8. Find a race I missed."
- "Interview me on M4. Don't give answers until I have tried."
- "Give me a hint for M5-9, not the solution."
- "Review this Terraform plan before I apply it."

---

## 9. References

**Specifications:** [RFC 9110 HTTP](https://www.rfc-editor.org/rfc/rfc9110.html) · [RFC 9457 Problem Details](https://www.rfc-editor.org/rfc/rfc9457.html) · [RFC 9700 OAuth security](https://www.rfc-editor.org/rfc/rfc9700.html) · [OAuth 2.1 draft](https://datatracker.ietf.org/doc/draft-ietf-oauth-v2-1/) · [OWASP Top 10:2025](https://owasp.org/Top10/2025/)

**Documentation:** [.NET 11](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-11/overview) · [EF Core 11 breaking changes](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-11.0/breaking-changes) · [PostgreSQL 19](https://www.postgresql.org/docs/19/release-19.html) · [Kafka 4.4](https://kafka.apache.org/44/getting-started/upgrade/) · [Kafka CVE-2026-114938 advisory](https://kafka.apache.org/blog/2026/11/19/mitigating-cve-2026-114938-java4shell-in-apache-kafka-deployments/) · [RabbitMQ](https://www.rabbitmq.com/docs) · [Kubernetes](https://kubernetes.io/docs/home/) · [Argo CD](https://argo-cd.readthedocs.io/en/stable/) · [Terraform](https://developer.hashicorp.com/terraform/docs) · [Elastic](https://www.elastic.co/docs) · [Ansible](https://docs.ansible.com/) · [Velero](https://velero.io/docs/) · [Falco](https://falco.org/docs/) · [OPA](https://www.openpolicyagent.org/docs) · [KubeOps](https://github.com/dotnet/dotnet-operator-sdk) · [Kestrel](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel) · [ASP.NET Core on IIS](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/iis/) · [Aspire](https://aspire.dev/) · [Azure landing zones](https://learn.microsoft.com/en-us/azure/cloud-adoption-framework/ready/landing-zone/) · [Google SRE books](https://sre.google/books/) · [DORA metrics](https://dora.dev/guides/dora-metrics-four-keys/)

**Version checks:** [endoflife.date](https://endoflife.date) · [Confluent and Kafka compatibility](https://docs.confluent.io/platform/current/installation/versions-interoperability.html) · [Istio and Kubernetes compatibility](https://istio.io/latest/docs/releases/supported-releases/) · [AKS](https://learn.microsoft.com/en-us/azure/aks/supported-kubernetes-versions) · [EKS](https://docs.aws.amazon.com/eks/latest/userguide/kubernetes-versions.html) · [GKE](https://cloud.google.com/kubernetes-engine/docs/release-schedule) · [Azure PostgreSQL](https://learn.microsoft.com/en-us/azure/postgresql/flexible-server/concepts-supported-versions)

**Book:** *Designing Data-Intensive Applications* by Martin Kleppmann covers most of the theory behind M3 to M5.

Recheck section 3 at the start of each milestone. Upgrade between milestones, not in the middle of one.
