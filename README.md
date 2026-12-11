# SKEDREN — ASP.NET Core MVC + PostgreSQL

A small learning/demo online shop with 20 seeded products, server-side search and sorting, a PostgreSQL-backed cart, stock reservation, and demo checkout. It uses **raw SQL with Npgsql** and does **not** use Entity Framework Core.

## Requirements

- .NET 10 SDK
- PostgreSQL 14+ (local install or Docker)

## 1. Create the database

Create a database named `shopdb`, then run the schema script from this folder:

```bash
createdb -U postgres shopdb
psql -U postgres -d shopdb -f database/schema.sql
```

If your PostgreSQL username is not `postgres`, replace it in those commands.

## 2. Configure the connection string

Edit `appsettings.json` and set the PostgreSQL password in `ConnectionStrings:ShopDb`:

```json
"ShopDb": "Host=localhost;Port=5432;Database=shopdb;Username=postgres;Password=YOUR_PASSWORD"
```

Alternatively, set an environment variable so you do not store a password in the source tree:

```bash
export ConnectionStrings__ShopDb='Host=localhost;Port=5432;Database=shopdb;Username=postgres;Password=YOUR_PASSWORD'
```

## 3. Run it

From the `ShopSite` directory:

```bash
dotnet restore
dotnet run
```

Open the URL printed in the terminal. The included launch profile normally uses:

- http://localhost:5143
- https://localhost:7143

The HTTPS development certificate may need to be trusted once:

```bash
dotnet dev-certs https --trust
```

## Features

- 20 sample products with local product photographs.
- Search across product name, description, brand and category.
- Category filter.
- Sort by newest, name, price ascending/descending, rating, and popularity.
- Cart is associated with a browser session and stored in PostgreSQL.
- Adding one item atomically decreases stock by one. Adding the same product again increments its cart quantity.
- Removing one item returns one unit to stock.
- Demo checkout writes an order and order-item rows. It does not collect payment or contact a payment provider.

## Where the raw SQL is

All SQL is in `Data/ShopRepository.cs`:

- `SearchProductsAsync`: product search, category filter, sort, and joins to `categories`, `brands`, plus an aggregated `product_reviews` subquery.
- `GetCategoriesAsync`: category list.
- `GetCartCountAsync`: joins `carts` to `cart_items`.
- `GetCartAsync`: joins `carts`, `cart_items`, `products`, `categories`, and `brands`.
- `AddToCartAsync`: transaction; conditional stock decrement, cart creation, and cart-item upsert.
- `RemoveOneFromCartAsync`: transaction; reduce/delete cart row and restore stock.
- `CheckoutAsync`: transaction; creates an `orders` row, copies cart rows into `order_items`, then clears the cart.

All user-provided search and ID values are passed as SQL parameters. The sort clause is chosen from a fixed whitelist, not directly from user input.

## Database tables

`categories`, `brands`, `products`, `product_reviews`, `carts`, `cart_items`, `orders`, and `order_items`.

## Important demo limitations before putting it on the public internet

This is a learning project, not a production-ready commerce platform. It has no user accounts, address/shipping workflow, tax calculation, payment gateway, admin inventory interface, rate limiting, or automated test suite. Carts are anonymous and tied to a browser session. Stock is reserved when a product is added to the cart; if a customer abandons the cart, the stock remains reserved until the cart is manually cleared/expired (a production system should implement reservation expiry). Do not use real customer data or real payments without adding those systems and reviewing security.

## Publish for deployment

For a Linux server with the .NET 10 runtime installed:

```bash
dotnet publish -c Release -o ./publish
```

Copy the contents of `publish/` to the server, configure `ConnectionStrings__ShopDb` as an environment variable, ensure the PostgreSQL schema has been applied, and run:

```bash
ASPNETCORE_URLS=http://127.0.0.1:8080 dotnet ShopSite.dll
```

Put Nginx or Caddy in front of Kestrel to provide HTTPS and a public domain. Use a managed PostgreSQL database or a properly secured PostgreSQL server. Never expose PostgreSQL's port publicly without appropriate network controls.

## Refresh an existing Docker database after the SKEDREN rebrand

PostgreSQL initialization scripts run only when the named volume is first created. If you already have a running `shopdata` volume from an earlier version, rebuild the web image and run the included one-time data update:

```bash
docker compose up --build -d
docker compose exec -T db psql -U shopuser -d shopdb -f /migrations/refresh-skedren.sql
```

This updates the existing seeded brand name and switches the 20 product records to the locally bundled JPG product photographs. It does not delete carts, orders, or the database volume.
