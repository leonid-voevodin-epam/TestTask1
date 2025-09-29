namespace MeterReadings.Server.BL.Abstractions;

public record FileProcessingResult(int SuccessfulCount, int FailedCount)
{
}
