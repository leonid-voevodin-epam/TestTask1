using MeterReadings.Server.DB.Abstractions;
using Microsoft.Extensions.Logging;
using nietras.SeparatedValues;
using System.Globalization;

namespace MeterReadings.Server.BL;

public interface ICsvParser
{
    Task<(HashSet<MeterReading> UniqueReadings, HashSet<int> UniqueAccountIds, int FailedCount)> ParseAsync(Stream content, CancellationToken cancellationToken);
}

internal class CsvParser : ICsvParser
{
    private const string AccountIdColumn = "AccountId";
    private const string DateTimeColumn = "MeterReadingDateTime";
    private const string ValueColumn = "MeterReadValue";
    private readonly ILogger<CsvParser> _logger;

    public CsvParser(ILogger<CsvParser> logger)
    {
        _logger = logger;
    }

    public async Task<(HashSet<MeterReading> UniqueReadings, HashSet<int> UniqueAccountIds, int FailedCount)> ParseAsync(Stream content, CancellationToken cancellationToken)
    {
        var failedCount = 0;

        HashSet<MeterReading> uniqueReadings = [];
        HashSet<int> uniqueAccountIds = [];

        try
        {
            using var reader = await Sep.Auto.Reader(o => o with { CultureInfo = CultureInfo.GetCultureInfo("fr-FR") }).FromAsync(content, cancellationToken);

            if (!await reader.MoveNextAsync(cancellationToken))
            {
                throw new Exception("File is empty");
            }

            if (!reader.HasHeader
                || reader.IsEmpty
                || reader.Header.IsEmpty)
            {
                throw new Exception("No header in the file");
            }

            // Check, if mandatory columns are present in the file
            if (!reader.Header.TryIndexOf(AccountIdColumn, out var accountIdColumnIndex)
                || !reader.Header.TryIndexOf(DateTimeColumn, out var dateTimeColumnIndex)
                || !reader.Header.TryIndexOf(ValueColumn, out var valueColumnIndex))
            {
                throw new Exception($"Some of mandatory columns were not present in the header.");
            }

            // Parse and initial de-duplicate
            do
            {
                var row = reader.Current;
                try
                {
                    if (!TryParseCell<int>(accountIdColumnIndex, AccountIdColumn, row, out var accountId)
                        || !TryParseCell<DateTime>(dateTimeColumnIndex, DateTimeColumn, row, out var readAt)
                        || !TryParseCell<uint>(valueColumnIndex, ValueColumn, row, out var value)) // Assuming that leading zeroes are not mandatory
                    {
                        failedCount++;
                        continue;
                    }

                    if (value > 99_999)
                    {
                        _logger.LogError("Error parsing row index = {rowIndex}: {column}({columnIndex}) number excess 5 digits: '{value}'", row.RowIndex, ValueColumn, valueColumnIndex, value);
                        failedCount++;
                        continue;
                    }

                    var duplicate = !uniqueReadings.Add(new MeterReading(accountId, readAt, value));
                    if (duplicate)
                    {
                        _logger.LogError("Duplicated values in row index = {rowIndex}: {AccountIdColumn} = '{accountId}', {DateTimeColumn} = '{readAt}', {ValueColumn} = '{value}'", row.RowIndex, AccountIdColumn, accountId, DateTimeColumn, readAt, ValueColumn, value);
                        failedCount++;
                        continue;
                    }

                    uniqueAccountIds.Add(accountId);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Error parsing row index = {RowIndex}", row.RowIndex);
                    failedCount++;
                }
            } while (await reader.MoveNextAsync(cancellationToken));

            return (uniqueReadings, uniqueAccountIds, failedCount);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error parsing file");

            // Exceptions, thrown above, are for the state when we cannot continue, so exit by re-throwing
            throw;
        }

        bool TryParseCell<T>(int columnIndex, string column, SepReader.Row row, out T value) where T : struct, ISpanParsable<T>
        {
            var cell = row[columnIndex];
            if (!cell.TryParse<T>(out value))
            {
                _logger.LogError("Error parsing row index = {rowIndex}: {column}({columnIndex}) value cannot be parsed: '{cellValue}'", row.RowIndex, column, columnIndex, cell.ToString());
                value = default;
                return false;
            }

            return true;
        }
    }
}
