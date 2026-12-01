
CREATE TABLE IF NOT EXISTS ticks
(
    id          uuid            NOT NULL,
    source      text            NOT NULL,
    ticker      text            NOT NULL,
    price       numeric(38, 18) NOT NULL CHECK (price > 0),
    volume      numeric(38, 18) NOT NULL CHECK (volume >= 0),
    "timestamp" timestamp       NOT NULL,
    received_at timestamp       NOT NULL,
    inserted_at timestamp       NOT NULL DEFAULT (timezone('utc', now())),
    CONSTRAINT pk_ticks PRIMARY KEY (id, "timestamp")
);

CREATE INDEX IF NOT EXISTS ix_ticks_ticker_timestamp
    ON ticks (ticker, "timestamp" DESC);

CREATE INDEX IF NOT EXISTS ix_ticks_source_timestamp
    ON ticks (source, "timestamp" DESC);
