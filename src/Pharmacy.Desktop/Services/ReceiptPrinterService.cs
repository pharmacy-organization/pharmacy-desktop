using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Pharmacy.Core.Sales;

namespace Pharmacy.Desktop.Services;

/// <summary>
/// Sends a built receipt straight to a raw/thermal printer. The web app
/// reaches the printer through QZ Tray (a websocket bridge a browser can't do
/// without) — this app is already native, so it talks to the OS spooler
/// directly: <c>winspool</c> raw jobs on Windows, CUPS raw printing
/// (<c>lp -o raw</c>) everywhere else. <see cref="ReceiptSettings.PrinterName"/>
/// null means "the OS default printer" on both paths.
/// </summary>
public sealed class ReceiptPrinterService(ReceiptSettings settings)
{
    /// <summary>Formats and prints an order's receipt. Throws on failure — callers decide how loud to be about it.</summary>
    public Task PrintAsync(OrderDetail order, CancellationToken cancellationToken = default)
    {
        var bytes = ReceiptFormatter.BuildEscPos(order, settings);

        return PrintRawAsync(bytes, cancellationToken);
    }

    private Task PrintRawAsync(byte[] data, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            return Task.Run(() => WindowsRawPrint.Print(settings.PrinterName, data), cancellationToken);
        }

        return PrintViaCupsAsync(data, cancellationToken);
    }

    /// <summary>
    /// CUPS raw printing via the <c>lp</c> CLI (present on Linux and macOS).
    /// The printer's CUPS queue must itself be configured raw/passthrough —
    /// same requirement the web app's README already documents for the
    /// SpeedX SP-200U, just reached from a different process now.
    /// </summary>
    private async Task PrintViaCupsAsync(byte[] data, CancellationToken cancellationToken)
    {
        var args = "-o raw";

        if (!string.IsNullOrWhiteSpace(settings.PrinterName))
        {
            args = $"-d {settings.PrinterName} " + args;
        }

        var psi = new ProcessStartInfo("lp", args)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Could not start the 'lp' print command.");

        await process.StandardInput.BaseStream.WriteAsync(data, cancellationToken);
        process.StandardInput.Close();

        var error = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(error) ? $"'lp' exited with code {process.ExitCode}." : error.Trim());
        }
    }
}

/// <summary>P/Invoke wrapper over <c>winspool.drv</c> for a raw (pre-formatted) print job — the standard way a Windows app feeds a receipt printer ESC/POS bytes without the spooler reinterpreting them.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsRawPrint
{
    public static void Print(string? printerName, byte[] data)
    {
        var name = printerName ?? DefaultPrinterName()
            ?? throw new InvalidOperationException("No default printer is configured.");

        if (!OpenPrinter(name, out var printer, IntPtr.Zero))
        {
            throw new InvalidOperationException($"Could not open printer '{name}'.");
        }

        try
        {
            var docInfo = new DocInfo1
            {
                DocName = "Receipt",
                DataType = "RAW",
            };

            var job = StartDocPrinter(printer, 1, ref docInfo);

            if (job == 0)
            {
                throw new InvalidOperationException("Could not start the print job.");
            }

            try
            {
                if (!StartPagePrinter(printer))
                {
                    throw new InvalidOperationException("Could not start the print page.");
                }

                var buffer = Marshal.AllocHGlobal(data.Length);

                try
                {
                    Marshal.Copy(data, 0, buffer, data.Length);

                    if (!WritePrinter(printer, buffer, data.Length, out var written) || written != data.Length)
                    {
                        throw new InvalidOperationException("Could not write to the printer.");
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }

                EndPagePrinter(printer);
            }
            finally
            {
                EndDocPrinter(printer);
            }
        }
        finally
        {
            ClosePrinter(printer);
        }
    }

    private static string? DefaultPrinterName()
    {
        var buffer = new char[256];
        var size = buffer.Length;

        return GetDefaultPrinter(buffer, ref size) ? new string(buffer, 0, size - 1) : null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo1
    {
        public string DocName;
        public string? OutputFile;
        public string DataType;
    }

    [DllImport("winspool.drv", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool OpenPrinter(string printerName, out IntPtr printer, IntPtr defaults);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr printer);

    [DllImport("winspool.drv", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int StartDocPrinter(IntPtr printer, int level, ref DocInfo1 docInfo);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr printer);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr printer);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr printer);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr printer, IntPtr data, int bufferSize, out int written);

    [DllImport("winspool.drv", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetDefaultPrinter(char[] buffer, ref int size);
}
