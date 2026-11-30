using System.Globalization;
using System.Text.RegularExpressions;

namespace AgentBell;

internal sealed class SunshineTarget(string path)
{
    private const string Started = "New streaming session started [active sessions: ";
    private const string DisplaySelected = "Using client-specified display: ";
    private static readonly Regex CaptureSize = new(@"Capture: ([0-9]+)x([0-9]+), Offset:");

    internal readonly record struct Capture(string? Device, int Width, int Height);

    private FileTail? tail;
    private int activeSessions;
    private bool connected;
    private Capture capture;
    private DateTime creationTime;
    private long lastLength;

    internal Capture? ReadCapture()
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                Reset();
                return null;
            }

            if (tail is null || file.CreationTimeUtc != creationTime || file.Length < lastLength)
            {
                Reset();
                creationTime = file.CreationTimeUtc;
                tail = new FileTail(path, skipExisting: false);
            }

            tail.Read(path, Apply);
            lastLength = file.Length;
            return connected && activeSessions == 1 ? capture : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal void Apply(string line)
    {
        if (line.IndexOf("streaming session", StringComparison.Ordinal) < 0 &&
            line.IndexOf("CLIENT ", StringComparison.Ordinal) < 0 &&
            line.IndexOf(DisplaySelected, StringComparison.Ordinal) < 0 &&
            line.IndexOf("Capture: ", StringComparison.Ordinal) < 0)
            return;

        string text = line.TrimEnd();
        int start = text.IndexOf(Started, StringComparison.Ordinal);
        if (start >= 0)
        {
            int countStart = start + Started.Length;
            int end = text.IndexOf(']', countStart);
            if (end > countStart && int.TryParse(text.Substring(countStart, end - countStart), out int parsed))
                activeSessions = parsed;

            connected = false;
            capture = default;
        }
        else if (text.EndsWith("CLIENT DISCONNECTED", StringComparison.Ordinal))
        {
            activeSessions = Math.Max(0, activeSessions - 1);
            connected = false;
            capture = default;
        }
        else if (text.EndsWith("CLIENT CONNECTED", StringComparison.Ordinal))
        {
            connected = true;
        }
        else if (connected && activeSessions == 1)
        {
            int selected = text.IndexOf(DisplaySelected, StringComparison.Ordinal);
            if (selected >= 0)
            {
                string device = text.Substring(selected + DisplaySelected.Length).Trim();
                if (device.Length > 0)
                    capture = capture with { Device = device };
                return;
            }

            var size = CaptureSize.Match(text);
            if (size.Success &&
                int.TryParse(size.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int width) &&
                int.TryParse(size.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int height) &&
                width > 0 && height > 0)
                capture = capture with { Width = width, Height = height };
        }
    }

    private void Reset()
    {
        tail = null;
        lastLength = 0;
        activeSessions = 0;
        connected = false;
        capture = default;
    }
}
