-- This schema is installed only in the separate M2 database.
CREATE TABLE public.accounts (
    id uuid PRIMARY KEY,
    display_name text NOT NULL CHECK (length(display_name) BETWEEN 2 AND 48),
    email text NOT NULL UNIQUE CHECK (email = lower(email)),
    password_hash text NOT NULL,
    is_mover boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now()
);
-- A single removal company operates this desk. Concurrent enrolments have one winner.
CREATE UNIQUE INDEX one_mover ON public.accounts (is_mover) WHERE is_mover;

CREATE TABLE public.move_quotes (
    number bigint GENERATED ALWAYS AS IDENTITY (START WITH 1001) PRIMARY KEY,
    customer uuid NOT NULL REFERENCES public.accounts(id),
    request_id uuid NOT NULL,
    move jsonb NOT NULL CHECK (jsonb_typeof(move) = 'object' AND move ? 'qty'),
    estimated_route integer NOT NULL CHECK (estimated_route > 0),
    estimated_load integer NOT NULL CHECK (estimated_load > 0),
    estimated_stairs integer NOT NULL CHECK (estimated_stairs >= 0),
    estimated_extras integer NOT NULL CHECK (estimated_extras >= 0),
    status text NOT NULL DEFAULT 'Requested',
    created_at timestamptz NOT NULL DEFAULT now(),
    quoted_at timestamptz,
    decided_at timestamptz,
    amount integer CHECK (amount BETWEEN 1 AND 999999),
    comment text CHECK (length(comment) <= 400),
    CONSTRAINT one_request_per_customer UNIQUE (customer, request_id),
    CONSTRAINT valid_lifecycle CHECK (
        (status='Requested' AND amount IS NULL AND comment IS NULL AND quoted_at IS NULL AND decided_at IS NULL)
        OR (status='Quoted' AND amount IS NOT NULL AND comment IS NOT NULL AND quoted_at IS NOT NULL AND decided_at IS NULL)
        OR (status IN ('Accepted','Declined') AND amount IS NOT NULL AND comment IS NOT NULL AND quoted_at IS NOT NULL AND decided_at IS NOT NULL)
    )
);
CREATE INDEX customer_quotes ON public.move_quotes (customer, number DESC);
