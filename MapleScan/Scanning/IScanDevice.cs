namespace MapleScan.Scanning;

public interface IScanDevice
{
    Task ScanPageAsync(string outputFilePath, CancellationToken cancellationToken);
}
