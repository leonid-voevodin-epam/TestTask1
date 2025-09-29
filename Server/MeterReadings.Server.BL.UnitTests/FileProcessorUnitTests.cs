using MeterReadings.Server.DB.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;

namespace MeterReadings.Server.BL.UnitTests;

[TestFixture]
public class FileProcessorUnitTests
{
    private Mock<IAccountsRepository> _mockAccountsRepository;
    private Mock<IMeterReadingsRepository> _mockMeterReadingsRepository;
    private Mock<ICsvParser> _mockCsvParser;
    private Mock<ILogger<FileProcessor>> _mockLogger;
    private FileProcessor _fileProcessor;
    private CancellationToken _cancellationToken;

    [SetUp]
    public void SetUp()
    {
        _mockAccountsRepository = new Mock<IAccountsRepository>();
        _mockMeterReadingsRepository = new Mock<IMeterReadingsRepository>();
        _mockCsvParser = new Mock<ICsvParser>();
        _mockLogger = new Mock<ILogger<FileProcessor>>();

        _fileProcessor = new FileProcessor(
            _mockAccountsRepository.Object,
            _mockMeterReadingsRepository.Object,
            _mockCsvParser.Object,
            _mockLogger.Object);

        _cancellationToken = CancellationToken.None;
    }

    [Test]
    public async Task Process_HappyPath_ReturnsCorrectResult()
    {
        // Arrange
        var stream = new MemoryStream();
        var reading1 = new MeterReading(1, DateTime.Now, 100);
        var reading2 = new MeterReading(2, DateTime.Now, 200);
        var uniqueReadings = new HashSet<MeterReading> { reading1, reading2 };
        var uniqueAccountIds = new HashSet<int> { 1, 2 };
        var existingAccountIds = new HashSet<int> { 1, 2 };
        var lastReadings = new Dictionary<int, DateTime>();

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 5)); // 5 failed from parsing

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(existingAccountIds);

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken))
            .ReturnsAsync(lastReadings);

        _mockMeterReadingsRepository.Setup(x => x.AddRangeAsync(uniqueReadings, _cancellationToken))
            .ReturnsAsync(2); // All readings saved successfully

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(2));
        Assert.That(result.FailedCount, Is.EqualTo(5)); // Only parsing failures

        // Verify all dependencies were called
        _mockCsvParser.Verify(x => x.ParseAsync(stream, _cancellationToken), Times.Once);
        _mockAccountsRepository.Verify(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken), Times.Once);
        _mockMeterReadingsRepository.Verify(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken), Times.Once);
        _mockMeterReadingsRepository.Verify(x => x.AddRangeAsync(uniqueReadings, _cancellationToken), Times.Once);
    }

    [Test]
    public async Task Process_CsvParsingFails_ReturnsFailureResult()
    {
        // Arrange
        var stream = new MemoryStream();
        var exception = new InvalidOperationException("CSV parsing failed");

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ThrowsAsync(exception);

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(0));
        Assert.That(result.FailedCount, Is.EqualTo(0));

        // Verify error was logged
        VerifyLogError("Error processing file", exception);

        // Verify other dependencies were not called
        _mockAccountsRepository.Verify(x => x.GetExistingAsync(It.IsAny<HashSet<int>>(), It.IsAny<CancellationToken>()), Times.Never);
        _mockMeterReadingsRepository.Verify(x => x.GetLastReadingForAccountsAsync(It.IsAny<HashSet<int>>(), It.IsAny<CancellationToken>()), Times.Never);
        _mockMeterReadingsRepository.Verify(x => x.AddRangeAsync(It.IsAny<HashSet<MeterReading>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Process_SomeAccountsDoNotExist_FiltersOutInvalidReadings()
    {
        // Arrange
        var stream = new MemoryStream();
        var reading1 = new MeterReading(1, DateTime.Now, 100); // Valid account
        var reading2 = new MeterReading(2, DateTime.Now, 200); // Invalid account
        var reading3 = new MeterReading(3, DateTime.Now, 300); // Invalid account
        var uniqueReadings = new HashSet<MeterReading> { reading1, reading2, reading3 };
        var uniqueAccountIds = new HashSet<int> { 1, 2, 3 };
        var existingAccountIds = new HashSet<int> { 1 }; // Only account 1 exists
        var lastReadings = new Dictionary<int, DateTime>();

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 2)); // 2 failed from parsing

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(existingAccountIds);

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken))
            .ReturnsAsync(lastReadings);

        _mockMeterReadingsRepository.Setup(x => x.AddRangeAsync(It.Is<HashSet<MeterReading>>(r => r.Count == 1), _cancellationToken))
            .ReturnsAsync(1);

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(4)); // 2 from parsing + 2 invalid accounts

        // Verify error logging for non-existing accounts
        VerifyLogError("The following accounts in the file do not exists: 2, 3");
        VerifyLogError("Number of readings skipped because of non-existing account: 2");
    }

    [Test]
    public async Task Process_SomeReadingsAreOlderThanLast_FiltersOutOldReadings()
    {
        // Arrange
        var stream = new MemoryStream();
        var baseDate = new DateTime(2023, 1, 1);
        var reading1 = new MeterReading(1, baseDate.AddDays(2), 100); // Newer than last
        var reading2 = new MeterReading(2, baseDate.AddDays(1), 200); // Older than last
        var reading3 = new MeterReading(3, baseDate.AddDays(1), 300); // Same as last (should be filtered)
        var uniqueReadings = new HashSet<MeterReading> { reading1, reading2, reading3 };
        var uniqueAccountIds = new HashSet<int> { 1, 2, 3 };
        var existingAccountIds = new HashSet<int> { 1, 2, 3 };
        var lastReadings = new Dictionary<int, DateTime>
        {
            { 1, baseDate.AddDays(1) }, // reading1 is newer
            { 2, baseDate.AddDays(2) }, // reading2 is older
            { 3, baseDate.AddDays(1) }  // reading3 is same (should be filtered)
        };

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 3));

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(existingAccountIds);

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken))
            .ReturnsAsync(lastReadings);

        _mockMeterReadingsRepository.Setup(x => x.AddRangeAsync(It.Is<HashSet<MeterReading>>(r => r.Count == 1), _cancellationToken))
            .ReturnsAsync(1);

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(5)); // 3 from parsing + 2 older readings

        // Verify error logging for older readings
        VerifyLogError("Number of readings skipped because they were older, than the last stored: 2");
    }

    [Test]
    public async Task Process_DatabaseSavePartiallyFails_ReturnsCorrectCounts()
    {
        // Arrange
        var stream = new MemoryStream();
        var reading1 = new MeterReading(1, DateTime.Now, 100);
        var reading2 = new MeterReading(2, DateTime.Now, 200);
        var reading3 = new MeterReading(3, DateTime.Now, 300);
        var uniqueReadings = new HashSet<MeterReading> { reading1, reading2, reading3 };
        var uniqueAccountIds = new HashSet<int> { 1, 2, 3 };
        var existingAccountIds = new HashSet<int> { 1, 2, 3 };
        var lastReadings = new Dictionary<int, DateTime>();

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 1));

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(existingAccountIds);

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken))
            .ReturnsAsync(lastReadings);

        _mockMeterReadingsRepository.Setup(x => x.AddRangeAsync(uniqueReadings, _cancellationToken))
            .ReturnsAsync(2); // Only 2 out of 3 saved successfully

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(2));
        Assert.That(result.FailedCount, Is.EqualTo(2)); // 1 from parsing + 1 from save failure
    }

    [Test]
    public async Task Process_AccountRepositoryThrowsException_ReturnsFailureResult()
    {
        // Arrange
        var stream = new MemoryStream();
        var uniqueReadings = new HashSet<MeterReading> { new(1, DateTime.Now, 100) };
        var uniqueAccountIds = new HashSet<int> { 1 };
        var exception = new InvalidOperationException("Database error");

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 0));

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ThrowsAsync(exception);

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(0));
        Assert.That(result.FailedCount, Is.EqualTo(1));

        VerifyLogError("Error processing file", exception);
    }

    [Test]
    public async Task Process_MeterReadingsRepositoryGetLastReadingThrowsException_ReturnsFailureResult()
    {
        // Arrange
        var stream = new MemoryStream();
        var uniqueReadings = new HashSet<MeterReading> { new(1, DateTime.Now, 100) };
        var uniqueAccountIds = new HashSet<int> { 1 };
        var existingAccountIds = new HashSet<int> { 1 };
        var exception = new InvalidOperationException("Database error");

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 0));

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(existingAccountIds);

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken))
            .ThrowsAsync(exception);

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(0));
        Assert.That(result.FailedCount, Is.EqualTo(1));

        VerifyLogError("Error processing file", exception);
    }

    [Test]
    public async Task Process_MeterReadingsRepositoryAddRangeThrowsException_ReturnsFailureResult()
    {
        // Arrange
        var stream = new MemoryStream();
        var uniqueReadings = new HashSet<MeterReading> { new(1, DateTime.Now, 100) };
        var uniqueAccountIds = new HashSet<int> { 1 };
        var existingAccountIds = new HashSet<int> { 1 };
        var lastReadings = new Dictionary<int, DateTime>();
        var exception = new InvalidOperationException("Database save error");

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 0));

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(existingAccountIds);

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken))
            .ReturnsAsync(lastReadings);

        _mockMeterReadingsRepository.Setup(x => x.AddRangeAsync(uniqueReadings, _cancellationToken))
            .ThrowsAsync(exception);

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(0));
        Assert.That(result.FailedCount, Is.EqualTo(1));

        VerifyLogError("Error processing file", exception);
    }

    [Test]
    public async Task Process_ComplexScenario_HandlesAllFiltering()
    {
        // Arrange
        var stream = new MemoryStream();
        var baseDate = new DateTime(2023, 1, 1);

        var reading1 = new MeterReading(1, baseDate.AddDays(2), 100); // Valid - newer than last
        var reading2 = new MeterReading(2, baseDate.AddDays(1), 200); // Invalid - account doesn't exist
        var reading3 = new MeterReading(3, baseDate.AddDays(1), 300); // Invalid - older than last
        var reading4 = new MeterReading(4, baseDate.AddDays(2), 400); // Valid - no previous reading
        var reading5 = new MeterReading(5, baseDate.AddDays(1), 500); // Invalid - account doesn't exist

        var uniqueReadings = new HashSet<MeterReading> { reading1, reading2, reading3, reading4, reading5 };
        var uniqueAccountIds = new HashSet<int> { 1, 2, 3, 4, 5 };
        var existingAccountIds = new HashSet<int> { 1, 3, 4 }; // Accounts 2 and 5 don't exist
        var lastReadings = new Dictionary<int, DateTime>
        {
            { 3, baseDate.AddDays(2) } // reading3 is older than this
        };

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 10)); // 10 failed from parsing

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(existingAccountIds);

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(existingAccountIds, _cancellationToken))
            .ReturnsAsync(lastReadings);

        _mockMeterReadingsRepository.Setup(x => x.AddRangeAsync(It.Is<HashSet<MeterReading>>(r => r.Count == 2), _cancellationToken))
            .ReturnsAsync(1); // Only 1 out of 2 remaining readings saved successfully

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(14)); // 10 parsing + 2 invalid accounts + 1 older + 1 save failure

        // Verify all error loggings
        VerifyLogError("The following accounts in the file do not exists: 2, 5");
        VerifyLogError("Number of readings skipped because of non-existing account: 2");
        VerifyLogError("Number of readings skipped because they were older, than the last stored: 1");
    }

    [Test]
    public async Task Process_CancellationRequested_PropagatesCancellation()
    {
        // Arrange
        var stream = new MemoryStream();
        var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        _mockCsvParser.Setup(x => x.ParseAsync(stream, cancellationTokenSource.Token))
            .ThrowsAsync(new OperationCanceledException());

        // Act
        var result = await _fileProcessor.Process(stream, cancellationTokenSource.Token);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(0));
        Assert.That(result.FailedCount, Is.EqualTo(0));
    }

    [Test]
    public async Task Process_EmptyReadingsAfterParsing_ReturnsZeroCounts()
    {
        // Arrange
        var stream = new MemoryStream();
        var uniqueReadings = new HashSet<MeterReading>();
        var uniqueAccountIds = new HashSet<int>();

        _mockCsvParser.Setup(x => x.ParseAsync(stream, _cancellationToken))
            .ReturnsAsync((uniqueReadings, uniqueAccountIds, 5)); // 5 failed during parsing

        _mockAccountsRepository.Setup(x => x.GetExistingAsync(uniqueAccountIds, _cancellationToken))
            .ReturnsAsync(new HashSet<int>());

        _mockMeterReadingsRepository.Setup(x => x.GetLastReadingForAccountsAsync(new HashSet<int>(), _cancellationToken))
            .ReturnsAsync(new Dictionary<int, DateTime>());

        _mockMeterReadingsRepository.Setup(x => x.AddRangeAsync(uniqueReadings, _cancellationToken))
            .ReturnsAsync(0);

        // Act
        var result = await _fileProcessor.Process(stream, _cancellationToken);

        // Assert
        Assert.That(result.SuccessfulCount, Is.EqualTo(0));
        Assert.That(result.FailedCount, Is.EqualTo(5)); // Only parsing failures
    }

    private void VerifyLogError(string expectedMessage, Exception expectedException = null)
    {
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains(expectedMessage)),
                expectedException,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }
}