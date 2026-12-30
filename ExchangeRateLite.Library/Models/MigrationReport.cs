namespace ExchangeRateLite.Library.Models;

public sealed class MigrationReport
{
    public List<string> Warnings { get; } = [];

    public bool HasWarnings => Warnings.Count > 0;

    public void AddWarning(string warning) => Warnings.Add(warning);
}
