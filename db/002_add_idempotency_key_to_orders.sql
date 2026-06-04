-- Migration: Add Idempotency Key Support to Orders Table
-- Description: Adds idempotency_key column to prevent duplicate order creation
--              and composite unique index on (user_id, idempotency_key)

-- Add the idempotency_key column to orders table
ALTER TABLE orders
ADD COLUMN idempotency_key VARCHAR(255);

-- Create a unique index on (user_id, idempotency_key) to prevent duplicates
-- This ensures that each user can only have one order with a given idempotency key
CREATE UNIQUE INDEX idx_orders_user_idempotency
ON orders(user_id, idempotency_key)
WHERE idempotency_key IS NOT NULL;
