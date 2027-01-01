-- Additive extension to the v2 quote schema, run under the startup migration lock.
-- No accepted quote is implicitly booked. Its owner and agreed price stay on the quote.
CREATE TABLE IF NOT EXISTS public.move_bookings (
    number bigint GENERATED ALWAYS AS IDENTITY (START WITH 1001) PRIMARY KEY,
    quote_number bigint NOT NULL UNIQUE REFERENCES public.move_quotes(number),
    collection_date date NOT NULL,
    collection_window text NOT NULL CHECK (collection_window IN ('Morning', 'Afternoon')),
    status text NOT NULL DEFAULT 'Pending',
    requested_at timestamptz NOT NULL,
    decided_at timestamptz,
    CONSTRAINT valid_booking_state CHECK (
        (status = 'Pending' AND decided_at IS NULL)
        OR (status IN ('Confirmed', 'Rejected') AND decided_at IS NOT NULL)
    )
);

-- The demo has one crew. Competing requests are allowed, but only one can be confirmed.
CREATE UNIQUE INDEX IF NOT EXISTS one_confirmed_collection
    ON public.move_bookings (collection_date, collection_window)
    WHERE status = 'Confirmed';
