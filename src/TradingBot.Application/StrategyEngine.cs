using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingBot.Domain;

namespace TradingBot.Application;

public sealed class StrategyEngine(IEnumerable<ITradingStrategy> strategies)
{
    public IReadOnlyList<StrategyDescriptor> GetStrategies() => strategies.Select(s => new StrategyDescriptor(s.Name, s.Description)).ToList();
    public ITradingStrategy Resolve(string name) => strategies.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("Unknown strategy.");
}

