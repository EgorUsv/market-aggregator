using MarketAggregator.Application.Validators;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Time.Testing;

namespace MarketAggregator.Tests.Validators;

public sealed class TickValidatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private readonly FakeTimeProvider _time = new(Now);

    private static Tick ValidTick() => new()
    {
        Source = "alpha",
        Ticker = "BTC/USD",
        Price = 64250.15m,
        Volume = 1.25m,
        Timestamp = Now,
        ReceivedAt = Now,
    };

    private TickValidator CreateValidator()
        => new(new ValidationOptions(), _time);

    [Fact]
    public void Accepts_a_valid_tick()
    {
        Assert.True(CreateValidator().TryValidate(ValidTick(), out var reason));
        Assert.Equal(RejectReason.None, reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_non_positive_price(decimal price)
    {
        var tick = ValidTick() with { Price = price };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.NonPositivePrice, reason);
    }

    [Fact]
    public void Rejects_negative_volume()
    {
        var tick = ValidTick() with { Volume = -0.01m };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.NegativeVolume, reason);
    }

    [Theory]
    [InlineData("btc/usd")]
    [InlineData("BTCUSD")]
    [InlineData("")]
    public void Rejects_invalid_ticker(string ticker)
    {
        var tick = ValidTick() with { Ticker = ticker };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.InvalidTicker, reason);
    }

    [Fact]
    public void Rejects_price_that_would_overflow_the_database_column()
    {
        var tick = ValidTick() with { Price = 1e21m };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.PriceOutOfRange, reason);
    }

    [Fact]
    public void Rejects_volume_above_the_configured_maximum()
    {
        var tick = ValidTick() with { Volume = new ValidationOptions().MaxVolume + 1m };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.VolumeOutOfRange, reason);
    }

    [Fact]
    public void Options_reject_limits_that_do_not_fit_the_database_column()
    {
        var options = new ValidationOptions { MaxPrice = ValidationOptions.StorageLimit };

        Assert.Contains(options.Validate("Validation"), static e => e.Contains(nameof(ValidationOptions.MaxPrice), StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_default_timestamp()
    {
        var tick = ValidTick() with { Timestamp = default };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.InvalidTimestamp, reason);
    }

    [Fact]
    public void Rejects_timestamp_in_the_future_beyond_skew()
    {
        var tick = ValidTick() with { Timestamp = Now + TimeSpan.FromMinutes(1) };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.TimestampOutOfRange, reason);
    }

    [Fact]
    public void Rejects_timestamp_too_old()
    {
        var tick = ValidTick() with { Timestamp = Now - TimeSpan.FromHours(25) };

        Assert.False(CreateValidator().TryValidate(tick, out var reason));
        Assert.Equal(RejectReason.TimestampOutOfRange, reason);
    }
}
