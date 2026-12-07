# ShopEase microservices migration

ShopEase is being migrated with the strangler pattern so that each extraction
can be enabled independently and rolled back without changing user-facing
features.

## Completed phases

### Phase 1 - Catalog HTTP boundary

`ShopEase.CatalogService` is an independently runnable service. It owns the
HTTP boundary for product browsing and product administration.

### Phase 2 - Inventory reservation boundary

Ordering no longer changes stock directly. It creates a persisted, idempotent
inventory reservation through `IInventoryService`. Catalog exposes internal
reserve, release, and legacy-order restock endpoints. Order cancellation
releases the original reservation exactly once, and orders created before this
phase use an idempotent restock operation. Order and inventory transactions do
not overlap across processes; if saving an order fails, the inventory change is
compensated with an idempotent reinstate or restock-undo operation.

### Phase 3 - Catalog database ownership

Catalog now owns `ShopEase.CatalogService/catalog.db` and has its own EF Core
context and migrations. On the first startup only, it copies products,
inventory reservations, reservation items, and restock operations from the
legacy ShopEase database when the Catalog database is empty. The copy is
idempotent and preserves existing identifiers and stock values.

In microservice mode, product browsing, product administration, inventory,
wishlist product hydration, and review product validation all use the Catalog
HTTP API. The MVC application no longer reads or updates its legacy product or
inventory tables in this mode. Those tables remain temporarily as a rollback
copy; the application database no longer enforces product foreign keys for
reviews and wishlists.

The MVC application continues to use its in-process `ProductService` by
default. Set `Services:Catalog:UseRemote` to `true` to route the existing
product workflows through the Catalog service. The `microservices` launch
profile already supplies this setting.

### Phase 4 - Basket service

`ShopEase.BasketService` now owns cart contents behind an HTTP API. In
microservice mode, the MVC application keeps only an opaque basket identifier
in its session; item quantities, product snapshots, and totals are stored by
the Basket service. Basket changes are validated against Catalog, so the
existing stock and active-product rules are preserved.

The service uses Redis in its normal configuration, with a 30-minute sliding
expiration. Its local `http` launch profile uses distributed memory so the
three applications can be tested without installing Redis. Existing carts in
the legacy `ShoppingCart` session key are imported once when first accessed,
then the old session value is removed. The in-process cart remains the default
rollback path when `Services:Basket:UseRemote` is `false`.

### Phase 5 - Ordering service and database ownership

`ShopEase.OrderingService` now owns `ShopEase.OrderingService/ordering.db` and
exposes the existing checkout, order history, administration, status update,
and delivered-product eligibility operations over HTTP. On its first startup,
it copies orders and order items from the legacy ShopEase database only when
the Ordering database is empty. Identifiers, statuses, customer details,
prices, inventory reservation identifiers, and order-item snapshots are
preserved. The legacy tables remain unchanged as a rollback copy.

Inventory reservation, cancellation restocking, and failure compensation still
use the Catalog inventory API synchronously, preserving the Phase 2 safety
rules. Order-created and order-status events are recorded in an outbox within
the same Ordering database transaction and processed by a background worker.
This provides the durable boundary for later message-broker consumers without
making checkout depend on a broker.

Review eligibility now queries Ordering rather than reading the MVC order
tables. The in-process `OrderService` remains the default rollback path when
`Services:Ordering:UseRemote` is `false`.

### Phase 6 - Customer service

`ShopEase.CustomerService` now owns customer profile snapshots, saved
addresses, and wishlists in `ShopEase.CustomerService/customer.db`. On its
first startup, it copies Identity profile fields, addresses, and wishlist
records from the legacy ShopEase database only when the Customer database is
empty. Existing identifiers, default-address selection, wishlist timestamps,
and product identifiers are preserved. The legacy records remain unchanged as
a rollback copy.

Profile pages, checkout defaults, address management, wishlist changes, and
wishlist product hydration now use the Customer HTTP API in microservice mode.
Customer validates and hydrates wishlist products through Catalog. ASP.NET
Identity remains in the MVC application until Phase 7, so profile name and
phone updates are synchronized to the Identity account for authentication
claims. If the Identity update fails, the remote profile change is restored to
its previous value.

The in-process profile and wishlist services remain the default rollback path
when `Services:Customer:UseRemote` is `false`.

## Run locally

Configure `ShopEase.CatalogService`, `ShopEase.BasketService`,
`ShopEase.OrderingService`, `ShopEase.CustomerService`, and `ShopEase` as
startup projects in Visual Studio. Select the `http` profiles for the four services and the
`microservices` profile for ShopEase.

From terminals, the equivalent commands are:

```powershell
dotnet run --project ShopEase.CatalogService --launch-profile http
dotnet run --project ShopEase.BasketService --launch-profile http
dotnet run --project ShopEase.OrderingService --launch-profile http
dotnet run --project ShopEase.CustomerService --launch-profile http
dotnet run --project ShopEase --launch-profile microservices
```

Each command is a long-running web process, so use five terminals. Catalog
listens on `http://localhost:5260`, Basket on `http://localhost:5270`, Ordering
on `http://localhost:5280`, Customer on `http://localhost:5290`, and all four
services expose `/health`. Start Catalog first, Basket, Ordering, and Customer
next, and ShopEase last. This order ensures the owned databases are ready
before the MVC application routes traffic to them.

The `microservices` profile uses HTTPS for the MVC application. If the local
developer certificate is missing, run `dotnet dev-certs https --trust` once.

The committed API key is only a local-development key. Override
`CatalogApi__ApiKey` for Catalog and `Services__Catalog__ApiKey` for ShopEase
with the same secret outside local development.

To exercise Redis locally, run Redis on `localhost:6379` and start Basket
without its `http` launch profile, or override `BasketStorage__Provider=Redis`
and `BasketStorage__RedisConnection` with the desired connection string. Also
override `BasketApi__ApiKey` and `Services__Basket__ApiKey` with the same
non-development secret.

Also override `OrderingApi__ApiKey` for Ordering and
`Services__Ordering__ApiKey` for ShopEase with the same non-development
secret.

Override `CustomerApi__ApiKey` for Customer and
`Services__Customer__ApiKey` for ShopEase with the same non-development
secret.

## Rehearse cutover and rollback

Run the cutover test against a consistent snapshot before changing the
service flags. The test opens the source read-only, imports into disposable
service databases, and compares row counts and copied fields in both
directions. Its output contains totals and mismatch counts.

```powershell
$previousCutoverSource = $env:SHOPEASE_CUTOVER_SOURCE
try {
    $env:SHOPEASE_CUTOVER_SOURCE = (Resolve-Path 'ShopEase/shopease.db').Path
    dotnet test ShopEase.slnx --filter 'FullyQualifiedName~LegacyCutoverTests' --logger 'console;verbosity=detailed'
}
finally {
    $env:SHOPEASE_CUTOVER_SOURCE = $previousCutoverSource
}
```

For the actual cutover, pause writes, back up MVC and the service stores, and
identify which database owns each domain before importing. The startup
import skips populated destinations. Compare the chosen destination against
the final snapshot before enabling remote writes.

Before remote writes begin, rollback can return to the preserved MVC data.
After remote writes begin, pause writes and take consistent copies of all four
databases before changing the flags. Use the latest MVC copy for Identity and
Reviews, and the authoritative service copies for Catalog, Ordering, and
Customer. From the repository root, create a new candidate in an existing
backup directory.

```powershell
dotnet run --project ShopEase.Rollback -- ./snapshots/mvc.db ./snapshots/catalog.db ./snapshots/ordering.db ./snapshots/customer.db ./snapshots/rollback-candidate.db
```

The tool opens its inputs read-only and keeps an existing candidate file
intact. On a new MVC copy it replaces the service-owned tables, including
deletions, and preserves identifiers and SQLite ID sequences. It rejects
missing baseline orders, inconsistent inventory reservations, an empty
Catalog or deleted items on cancellable orders, and Customer records that
disagree with MVC Identity. Resolve those conflicts on copies
before retrying. If MVC and a service accepted writes to the same domain
during cutover, reconcile those writes separately before using either copy
as authoritative.

Verify the candidate offline with local service flags before selecting it for
rollback. The tool does not change configuration, migrate Basket contents,
or replay Ordering outbox events. Retain the service backups for those
records. The integration rehearsal exercises an order created after cutover,
a deleted address, and cancellation against the restored MVC database.

## Pending migration phases

1. Phase 7: extract Identity as an OpenID Connect token issuer and make every API
   validate access tokens.
2. Phase 8: extract Reviews and maintain a local delivered-purchase projection from
   order events.
3. Phase 9: connect the outbox to a production message broker, then add service
   discovery/gateway configuration, distributed
   tracing, centralized logs, health aggregation, deployment manifests, and
   secret management.

Before switching remote services on by default, verify Basket against Redis,
add durable reconciliation for an unconfirmed Catalog reservation, and
run a staged cutover and rollback. The service projects also still reference
the MVC project. Move shared contracts and service-owned code before retiring
the local implementations.
