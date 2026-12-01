namespace MarketAggregator.Simulator.Generation;

public sealed class RandomWalkPriceModel
{
    private const double MinPrice = 1e-8;

    private readonly double _anchor;
    private readonly double _volatility;
    private readonly double _reversion;
    private readonly int _decimals;
    private double _price;

    public RandomWalkPriceModel(double start, int decimals, double volatility, double reversion = 0.005)
    {
        _anchor = start;
        _decimals = decimals;
        _volatility = volatility;
        _reversion = reversion;
        _price = start;
    }

    public static RandomWalkPriceModel ForSymbol(string symbol) => symbol switch
    {
        "BTC/USD" => new RandomWalkPriceModel(64_250.15, decimals: 2, volatility: 0.00035),
        "ETH/USD" => new RandomWalkPriceModel(3_128.42, decimals: 2, volatility: 0.00045),
        "SOL/USD" => new RandomWalkPriceModel(146.07, decimals: 4, volatility: 0.00080),
        "XRP/USD" => new RandomWalkPriceModel(0.5231, decimals: 6, volatility: 0.00090),
        "LTC/USD" => new RandomWalkPriceModel(78.44, decimals: 4, volatility: 0.00060),
        _ => new RandomWalkPriceModel(100.00, decimals: 4, volatility: 0.00100)
    };

    public decimal NextPrice()
    {
        var shock = StandardNormal() * _volatility;
        var pull = (_anchor - _price) / _anchor * _reversion;
        _price = Math.Max(_price * (1.0 + shock + pull), MinPrice);
        return Math.Round((decimal)_price, _decimals, MidpointRounding.AwayFromZero);
    }

    public decimal NextVolume()
    {
        var roll = Random.Shared.NextDouble();
        var size = roll < 0.95 ? roll * 0.5 : roll * 25.0;
        return Math.Round(Math.Max((decimal)size, 0.000001m), 6, MidpointRounding.AwayFromZero);
    }

    private static double StandardNormal()
    {
        var u1 = 1.0 - Random.Shared.NextDouble();
        var u2 = 1.0 - Random.Shared.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
