namespace ExchangeRateLite.Library.Services;

public interface IDateTimeProvider
{
    DateTime Now { get; }

    DateOnly Today { get; }
}
