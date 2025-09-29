using Microsoft.Extensions.Logging;
using Moq;
using System.Text;

namespace MeterReadings.Server.BL.UnitTests;

[TestFixture]
public class CsvParserUnitTests
{
    private Mock<ILogger<CsvParser>> _mockLogger;
    private CsvParser _csvParser;

    [SetUp]
    public void SetUp()
    {
        _mockLogger = new Mock<ILogger<CsvParser>>();
        _csvParser = new CsvParser(_mockLogger.Object);
    }

    [Test]
    public async Task ParseAsync_ValidCsv_ReturnsCorrectData()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,12345
            5678,23/04/2019 10:30,67890
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(2));
        Assert.That(result.UniqueAccountIds, Has.Count.EqualTo(2));
        Assert.That(result.FailedCount, Is.EqualTo(0));

        Assert.That(result.UniqueAccountIds, Contains.Item(1234));
        Assert.That(result.UniqueAccountIds, Contains.Item(5678));
    }

    [Test]
    public void ParseAsync_EmptyFile_ThrowsException()
    {
        // Arrange
        var stream = CreateStream("");
        var cancellationToken = CancellationToken.None;

        // Act & Assert
        var ex = Assert.ThrowsAsync<Exception>(
            () => _csvParser.ParseAsync(stream, cancellationToken));

        Assert.That(ex.Message, Is.EqualTo("File is empty"));
        VerifyLogError("Error parsing file");
    }

    [Test]
    public void ParseAsync_NoHeader_ThrowsException()
    {
        // Arrange
        var csvContent = "1234,22/04/2019 09:24,12345";
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act & Assert
        var ex = Assert.ThrowsAsync<Exception>(
            () => _csvParser.ParseAsync(stream, cancellationToken));

        Assert.That(ex.Message, Is.EqualTo("File is empty"));
        VerifyLogError("Error parsing file");
    }

    [Test]
    public void ParseAsync_MissingMandatoryColumns_ThrowsException()
    {
        // Arrange
        var csvContent = """
            AccountId,SomeOtherColumn
            1234,value
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act & Assert
        var ex = Assert.ThrowsAsync<Exception>(
            () => _csvParser.ParseAsync(stream, cancellationToken));

        Assert.That(ex.Message, Is.EqualTo("Some of mandatory columns were not present in the header."));
        VerifyLogError("Error parsing file");
    }

    [Test]
    public async Task ParseAsync_InvalidAccountId_CountsAsFailed()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            invalid,22/04/2019 09:24,12345
            5678,23/04/2019 10:30,67890
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(1));
        Assert.That(result.UniqueAccountIds, Has.Count.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(1));

        VerifyLogError("Error parsing row index = 1: AccountId(0) value cannot be parsed: 'invalid'");
    }

    [Test]
    public async Task ParseAsync_InvalidDateTime_CountsAsFailed()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,invalid-date,12345
            5678,23/04/2019 10:30,67890
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(1));

        VerifyLogError("Error parsing row index = 1: MeterReadingDateTime(1) value cannot be parsed: 'invalid-date'");
    }

    [Test]
    public async Task ParseAsync_InvalidMeterValue_CountsAsFailed()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,invalid
            5678,23/04/2019 10:30,67890
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(1));

        VerifyLogError("Error parsing row index = 1: MeterReadValue(2) value cannot be parsed: 'invalid'");
    }

    [Test]
    public async Task ParseAsync_MeterValueExceeds99999_CountsAsFailed()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,100000
            5678,23/04/2019 10:30,67890
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(1));

        VerifyLogError("Error parsing row index = 1: MeterReadValue(2) number excess 5 digits: '100000'");
    }

    [Test]
    public async Task ParseAsync_DuplicateReadings_CountsAsFailed()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,12345
            1234,22/04/2019 09:24,12345
            5678,23/04/2019 10:30,67890
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(2));
        Assert.That(result.UniqueAccountIds, Has.Count.EqualTo(2));
        Assert.That(result.FailedCount, Is.EqualTo(1));
    }

    [Test]
    public async Task ParseAsync_ValidCsvWithExtraColumns_IgnoresExtraColumns()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue,ExtraColumn
            1234,22/04/2019 09:24,12345,ignored
            5678,23/04/2019 10:30,67890,alsoingnored
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(2));
        Assert.That(result.UniqueAccountIds, Has.Count.EqualTo(2));
        Assert.That(result.FailedCount, Is.EqualTo(0));
    }

    [Test]
    public async Task ParseAsync_MeterValueAt99999_IsValid()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,99999
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(0));

        var reading = result.UniqueReadings.First();
        Assert.That(reading.Value, Is.EqualTo(99999u));
    }

    [Test]
    public async Task ParseAsync_ZeroMeterValue_IsValid()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,0
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(1));
        Assert.That(result.FailedCount, Is.EqualTo(0));

        var reading = result.UniqueReadings.First();
        Assert.That(reading.Value, Is.EqualTo(0u));
    }

    [Test]
    public void ParseAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,12345
            """;
        var stream = CreateStream(csvContent);
        var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        // Act & Assert
        Assert.ThrowsAsync<TaskCanceledException>(
            () => _csvParser.ParseAsync(stream, cancellationTokenSource.Token));
    }

    [Test]
    public async Task ParseAsync_MixedValidAndInvalidRows_ProcessesCorrectly()
    {
        // Arrange
        var csvContent = """
            AccountId,MeterReadingDateTime,MeterReadValue
            1234,22/04/2019 09:24,12345
            invalid,22/04/2019 09:24,12345
            5678,invalid-date,67890
            9012,23/04/2019 10:30,invalid
            3456,24/04/2019 11:00,100000
            7890,25/04/2019 12:00,54321
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(2));
        Assert.That(result.UniqueAccountIds, Has.Count.EqualTo(2));
        Assert.That(result.FailedCount, Is.EqualTo(4));

        Assert.That(result.UniqueAccountIds, Contains.Item(1234));
        Assert.That(result.UniqueAccountIds, Contains.Item(7890));
    }

    [Test]
    public async Task ParseAsync_ColumnsInDifferentOrder_ParsesCorrectly()
    {
        // Arrange
        var csvContent = """
            MeterReadValue,AccountId,MeterReadingDateTime
            12345,1234,22/04/2019 09:24
            67890,5678,23/04/2019 10:30
            """;
        var stream = CreateStream(csvContent);
        var cancellationToken = CancellationToken.None;

        // Act
        var result = await _csvParser.ParseAsync(stream, cancellationToken);

        // Assert
        Assert.That(result.UniqueReadings, Has.Count.EqualTo(2));
        Assert.That(result.UniqueAccountIds, Has.Count.EqualTo(2));
        Assert.That(result.FailedCount, Is.EqualTo(0));
    }

    private static Stream CreateStream(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        return new MemoryStream(bytes);
    }

    private void VerifyLogError(string expectedMessage)
    {
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains(expectedMessage)),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }
}
