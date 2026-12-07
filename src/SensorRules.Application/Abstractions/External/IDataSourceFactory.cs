namespace SensorRules.Application.Abstractions.External;

/// <summary>Opens the external inputs of a processing run. Implemented in Infrastructure (files today).</summary>
public interface IDataSourceFactory
{
    IReadingSource OpenReadings(string location);

    IRuleSource OpenRules(string location);
}

/// <summary>The reading source cannot be read at all (e.g. the input file does not exist).</summary>
public sealed class ReadingSourceException : Exception
{
    public ReadingSourceException()
    {
    }

    public ReadingSourceException(string message)
        : base(message)
    {
    }

    public ReadingSourceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}