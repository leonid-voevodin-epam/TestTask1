namespace MeterReadings.Server.DB.EF.Models;

internal class MeterReading
{
    public int AccountId { get; set; }
    public DateTime ReadAt { get; set; }
    public uint Value { get; set; }
}
