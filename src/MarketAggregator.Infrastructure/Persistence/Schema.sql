CREATE TABLE IF NOT EXISTS ticks (
    id BIGSERIAL PRIMARY KEY,
    source TEXT NOT NULL,
    ticker TEXT NOT NULL,
    price NUMERIC NOT NULL CHECK (price > 0),
    volume NUMERIC NOT NULL CHECK (volume >= 0),
    timestamp TIMESTAMPTZ NOT NULL,
    received_at TIMESTAMPTZ NOT NULL,
    UNIQUE (source, ticker, timestamp)
);

CREATE INDEX IF NOT EXISTS ix_ticks_ticker_timestamp ON ticks (ticker, timestamp DESC);