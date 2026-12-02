namespace SmartX.Api.Models;

public class SensorRecord
{
    public string MacAddress { get; set; } = "";
    public string Location { get; set; } = "";
    public string Category { get; set; } = "";

    // Attachment details. AttachmentPath holds the stored (encrypted) file's generated name, never a server path.
    public string? AttachmentPath { get; set; }
    public string? AttachmentName { get; set; }  // the original file name, used for downloads
    public string? AttachmentType { get; set; }  // Configuration | Photo | Log | Other
    public long? AttachmentSize { get; set; }    // bytes, before encryption
}

public class ReadingRequest
{
    public double Value { get; set; }
    public string Unit { get; set; } = "";
}