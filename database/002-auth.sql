-- 002-auth.sql: users, roles, profiles, and order workflow columns.
-- Safe to run more than once. Run AFTER schema.sql.
-- Existing database:  psql -U shopuser -d shopdb -f database/002-auth.sql

BEGIN;

-- 1) Users: one login table for both roles -------------------------------
CREATE TABLE IF NOT EXISTS users (
    id            SERIAL PRIMARY KEY,
    email         VARCHAR(254) NOT NULL,
    password_hash TEXT         NOT NULL,
    role          VARCHAR(20)  NOT NULL CHECK (role IN ('customer', 'manager')),
    name          VARCHAR(100) NOT NULL,
    phone         VARCHAR(30)  NOT NULL,
    created_at    TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- Email is unique regardless of upper/lower case.
CREATE UNIQUE INDEX IF NOT EXISTS ux_users_email ON users (LOWER(email));

-- 2) Role-specific data ---------------------------------------------------
CREATE TABLE IF NOT EXISTS customer_profiles (
    user_id          INT PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE,
    delivery_address TEXT NOT NULL DEFAULT ''
);

CREATE TABLE IF NOT EXISTS manager_profiles (
    user_id      INT PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE,
    access_level INT NOT NULL DEFAULT 1 CHECK (access_level >= 1)
);

-- 3) Carts and orders belong to a user (NULL = guest / old demo data) -----
ALTER TABLE carts  ADD COLUMN IF NOT EXISTS user_id INT REFERENCES users(id) ON DELETE SET NULL;
ALTER TABLE orders ADD COLUMN IF NOT EXISTS user_id INT REFERENCES users(id);

-- Delivery details are copied into the order at checkout, so later profile
-- changes never alter an order that was already placed.
ALTER TABLE orders ADD COLUMN IF NOT EXISTS delivery_address TEXT;
ALTER TABLE orders ADD COLUMN IF NOT EXISTS phone VARCHAR(30);
ALTER TABLE orders ADD COLUMN IF NOT EXISTS updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW();

-- 4) Order workflow: Placed -> Confirmed -> Delivered, or Cancelled -------
-- Old demo orders were already "finished", so they become Delivered and do
-- not appear in the manager's work queue.
ALTER TABLE orders DROP CONSTRAINT IF EXISTS ck_orders_status;
UPDATE orders SET status = 'Delivered' WHERE status = 'DemoCompleted';
ALTER TABLE orders ALTER COLUMN status SET DEFAULT 'Placed';
ALTER TABLE orders ADD CONSTRAINT ck_orders_status
    CHECK (status IN ('Placed', 'Confirmed', 'Delivered', 'Cancelled'));

CREATE INDEX IF NOT EXISTS ix_orders_user   ON orders(user_id);
CREATE INDEX IF NOT EXISTS ix_orders_status ON orders(status);
CREATE INDEX IF NOT EXISTS ix_carts_user    ON carts(user_id);

COMMIT;
