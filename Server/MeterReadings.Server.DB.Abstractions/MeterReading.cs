namespace MeterReadings.Server.DB.Abstractions;

public record MeterReading(int AccountId, DateTime ReadAt, uint Value)
{
}