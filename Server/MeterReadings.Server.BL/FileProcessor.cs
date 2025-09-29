using MeterReadings.Server.BL.Abstractions;
using MeterReadings.Server.DB.Abstractions;
using Microsoft.Extensions.Logging;

namespace MeterReadings.Server.BL;

internal class FileProcessor : IFileProcessor
{
    private readonly IAccountsRepository _accountsRepository;
    private readonly IMeterReadingsRepository _meterReadingsRepository;
    private readonly ICsvParser _csvParser;
    private readonly ILogger<FileProcessor> _logger;

    public FileProcessor(
        IAccountsRepository accountsRepository,
        IMeterReadingsRepository meterReadingsRepository,
        ICsvParser csvParser,
        ILogger<FileProcessor> logger)
    {
        _accountsRepository = accountsRepository;
        _meterReadingsRepository = meterReadingsRepository;
        _csvParser = csvParser;
        _logger = logger;
    }

    public async Task<FileProcessingResult> Process(Stream content, CancellationToken cancellationToken)
    {
        var successfulCount = 0;
        var failedCount = 0;
        int? rowsParced = null;

        HashSet<MeterReading> uniqueReadings = [];
        HashSet<int> uniqueAccountIds = [];

        try
        {
            (uniqueReadings, uniqueAccountIds, failedCount) = await _csvParser.ParseAsync(content, cancellationToken);
            rowsParced = uniqueReadings.Count;

            // Validate accounts
            var uniqueExistingAccountIds = await _accountsRepository.GetExistingAsync(uniqueAccountIds, cancellationToken);
            if (uniqueAccountIds.Count - uniqueExistingAccountIds.Count > 0)
            {
                _logger.LogError("The following accounts in the file do not exists: {accounts}", string.Join(", ", uniqueAccountIds.Except(uniqueExistingAccountIds)));
            }
            var readingsWithInvalidAccount = uniqueReadings.RemoveWhere(r => !uniqueExistingAccountIds.Contains(r.AccountId));
            if (readingsWithInvalidAccount > 0)
            {
                _logger.LogError("Number of readings skipped because of non-existing account: {readingsWithInvalidAccount}", readingsWithInvalidAccount);
                failedCount += readingsWithInvalidAccount;
            }

            // Filer by the last reading
            var lastReadings = await _meterReadingsRepository.GetLastReadingForAccountsAsync(uniqueExistingAccountIds, cancellationToken);
            var readingsOlderThanLast = uniqueReadings.RemoveWhere(r => lastReadings.ContainsKey(r.AccountId) && r.ReadAt <= lastReadings[r.AccountId]);
            if (readingsOlderThanLast > 0)
            {
                _logger.LogError("Number of readings skipped because they were older, than the last stored: {readingsOlderThanLast}", readingsOlderThanLast);
                failedCount += readingsOlderThanLast;
            }

            // Save to db
            successfulCount = await _meterReadingsRepository.AddRangeAsync(uniqueReadings, cancellationToken);
            failedCount += uniqueReadings.Count - successfulCount;

            return new FileProcessingResult(successfulCount, failedCount);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error processing file");
            return new FileProcessingResult(successfulCount, rowsParced ?? failedCount);
        }
    }
}
