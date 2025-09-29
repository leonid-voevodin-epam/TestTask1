namespace MeterReadings.Server.BL.Abstractions;

public interface IFileProcessor
{
    public Task<FileProcessingResult> Process(Stream content, CancellationToken cancellationToken);
}
