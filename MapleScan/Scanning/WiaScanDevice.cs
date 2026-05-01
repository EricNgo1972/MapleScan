using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MapleScan.Scanning;

/// <summary>
/// Drives a Windows Image Acquisition (WIA) scanner over COM. Ported from
/// spc-bridge's <c>WiaScanDevice</c> (the canonical implementation) — kept
/// behaviour-identical so any downstream fix to scanner-driver quirks can be
/// cherry-picked between projects.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WiaScanDevice : IScanDevice
{
    private const int ScannerDeviceType = 1;

    // WIA imaging-format GUIDs from wiadef.h. PNG keeps 1-bit B&W lossless and
    // compresses an A4 page down to ~20-50 KB — JPEG would force the data back
    // up to 8-bit and inflate file size 5-10×, while BMP isn't compressed at all.
    private const string WiaPngFormat = "{B96B3CAF-0728-11D3-9D7B-0000F81EF32E}";

    // WIA scan-property IDs from wiadef.h.
    private const int HorizontalResolutionPropertyId = 6147;
    private const int VerticalResolutionPropertyId   = 6148;
    private const int CurrentIntentPropertyId        = 6146;
    private const int BitsPerPixelPropertyId         = 4104;

    // Tuned for downstream OCR: 200 DPI is Tesseract's lower bound for clean
    // body text; 1-bit B&W with the "text" intent triggers the driver's
    // contrast-optimised threshold curve so faint print survives. Drivers that
    // can't honour 1-bit fall back silently to grayscale — still OCR-friendly.
    private const int DefaultScanDpi      = 200;
    private const int DefaultBitsPerPixel = 1;
    private const int TextIntent          = 0x00000004;

    public async Task ScanPageAsync(string outputFilePath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFilePath);
        cancellationToken.ThrowIfCancellationRequested();

        var directoryPath = Path.GetDirectoryName(outputFilePath);
        if (string.IsNullOrWhiteSpace(directoryPath))
            throw new InvalidOperationException("A valid scan output directory is required.");

        Directory.CreateDirectory(directoryPath);

        // WIA cannot be cancelled mid-scan: CancellationToken aborts the wait,
        // not the device. Documented behaviour, mirrored from spc-bridge.
        await RunStaAsync(() => ScanPageInternal(outputFilePath), cancellationToken);
    }

    private static void ScanPageInternal(string outputFilePath)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("WIA scanning is supported only on Windows.");

        object? deviceManager = null;
        object? deviceInfo = null;
        object? device = null;
        object? item = null;
        object? commonDialog = null;
        object? imageFile = null;

        try
        {
            var deviceManagerType = Type.GetTypeFromProgID("WIA.DeviceManager", throwOnError: true)
                ?? throw new InvalidOperationException("WIA DeviceManager is not available.");
            deviceManager = Activator.CreateInstance(deviceManagerType)
                ?? throw new InvalidOperationException("Failed to create WIA DeviceManager.");

            object? fallbackDeviceInfo = null;
            foreach (var candidate in (dynamic)((dynamic)deviceManager).DeviceInfos)
            {
                if ((int)((dynamic)candidate).Type != ScannerDeviceType)
                    continue;

                fallbackDeviceInfo ??= candidate;

                string? deviceName = null;
                try
                {
                    deviceName = ((dynamic)((dynamic)candidate).Properties["Name"]).Value as string;
                }
                catch
                {
                    deviceName = null;
                }

                if (!string.IsNullOrWhiteSpace(deviceName) &&
                    (deviceName.Contains("USB", StringComparison.OrdinalIgnoreCase) ||
                     deviceName.Contains("Scanner", StringComparison.OrdinalIgnoreCase)))
                {
                    deviceInfo = candidate;
                    break;
                }
            }

            deviceInfo ??= fallbackDeviceInfo
                ?? throw new InvalidOperationException("No WIA scanner was found.");

            device = ((dynamic)deviceInfo).Connect();
            item = ((dynamic)device).Items[1];
            ConfigureScanItem((dynamic)item);

            var commonDialogType = Type.GetTypeFromProgID("WIA.CommonDialog", throwOnError: true)
                ?? throw new InvalidOperationException("WIA CommonDialog is not available.");
            commonDialog = Activator.CreateInstance(commonDialogType)
                ?? throw new InvalidOperationException("Failed to create WIA CommonDialog.");

            for (var attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    imageFile = ((dynamic)commonDialog).ShowTransfer(item, WiaPngFormat, false);
                    break;
                }
                catch when (attempt == 0)
                {
                    Thread.Sleep(500);
                }
            }

            if (imageFile is null)
                throw new InvalidOperationException("The scanner did not return an image.");

            if (File.Exists(outputFilePath))
                File.Delete(outputFilePath);

            ((dynamic)imageFile).SaveFile(outputFilePath);
        }
        finally
        {
            ReleaseComObject(imageFile);
            ReleaseComObject(commonDialog);
            ReleaseComObject(item);
            ReleaseComObject(device);
            ReleaseComObject(deviceInfo);
            ReleaseComObject(deviceManager);
        }
    }

    private static void ConfigureScanItem(dynamic item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var properties = (dynamic)item.Properties;
        // Set Intent first — some drivers reset BitsPerPixel + DPI to their
        // intent-derived defaults when intent changes, so configuring it last
        // would overwrite our explicit choices.
        SetWiaProperty(properties, CurrentIntentPropertyId,        TextIntent);
        SetWiaProperty(properties, HorizontalResolutionPropertyId, DefaultScanDpi);
        SetWiaProperty(properties, VerticalResolutionPropertyId,   DefaultScanDpi);
        SetWiaProperty(properties, BitsPerPixelPropertyId,         DefaultBitsPerPixel);
    }

    private static void SetWiaProperty(dynamic properties, int propertyId, int value)
    {
        try { ((dynamic)properties[propertyId]).Value = value; }
        catch { /* Some drivers ignore individual property writes; not fatal. */ }
    }

    private static async Task RunStaAsync(Action action, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() =>
        {
            try { action(); tcs.SetResult(); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        await tcs.Task.WaitAsync(cancellationToken);
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
            Marshal.FinalReleaseComObject(value);
    }
}
