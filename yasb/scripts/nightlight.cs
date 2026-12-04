// Night Light helper for the YASB custom widget.
// Reads/writes the Windows Night Light state blob in the CloudStore registry.
//
// Rebuild (no admin needed):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize+ /target:winexe /out:"%USERPROFILE%\.config\yasb\scripts\nightlight.exe" "%USERPROFILE%\.config\yasb\scripts\nightlight.cs"
//
// Commands: status (Nerd Font glyph), statusplain, toggle, on, off
// /target:winexe is required so clicking the bar icon never opens a console window.

using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Win32;

class NightLight
{
    const string SubKey = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

    static byte[] GetData()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(SubKey, false))
        {
            if (key == null) throw new Exception("Night Light registry key not found.");
            var value = key.GetValue("Data") as byte[];
            if (value == null) throw new Exception("Night Light registry data not found.");
            return value;
        }
    }

    static int FindSignature(byte[] data, byte[] signature)
    {
        for (int i = 0; i <= data.Length - signature.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < signature.Length; j++)
            {
                if (data[i + j] != signature[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }

    static bool IsOn()
    {
        byte[] data = GetData();
        int sig = FindSignature(data, new byte[] { 0x2A, 0x2B, 0x0E });
        if (sig < 0) return false;
        int dataStart = sig + 8;
        if (data.Length < dataStart + 2) return false;
        return data[dataStart] == 0x10 && data[dataStart + 1] == 0x00;
    }

    static ulong DecodeVlq(byte[] data, int start)
    {
        ulong value = 0;
        int shift = 0;
        int i = start;
        while (i < data.Length)
        {
            byte b = data[i];
            value |= ((ulong)(b & 0x7F)) << shift;
            i++;
            if ((b & 0x80) == 0) break;
            shift += 7;
        }
        return value;
    }

    static byte[] EncodeVlq(ulong value)
    {
        var bytes = new List<byte>();
        do
        {
            byte b = (byte)(value & 0x7F);
            value >>= 7;
            if (value != 0) b |= 0x80;
            bytes.Add(b);
        } while (value != 0);
        return bytes.ToArray();
    }

    static void SetState(bool enable)
    {
        byte[] data = GetData();
        ulong oldTimestamp = DecodeVlq(data, 10);
        ulong nowTimestamp = (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ulong newTimestamp = Math.Max(nowTimestamp, oldTimestamp + 2);

        byte[] prefix = new byte[] { 0x43, 0x42, 0x01, 0x00, 0x0A, 0x02, 0x01, 0x00, 0x2A, 0x06 };
        byte[] timestamp = EncodeVlq(newTimestamp);
        byte[] middle = new byte[] { 0x2A, 0x2B, 0x0E };
        byte[] manual = new byte[] { 0xD0, 0x0A, 0x02, 0xC6, 0x14 };
        byte[] filetime = EncodeVlq((ulong)DateTime.UtcNow.ToFileTimeUtc());
        byte[] tail = new byte[] { 0x00, 0x00, 0x00, 0x00 };

        var payload = new List<byte>();
        if (enable)
        {
            payload.Add(0x10);
            payload.Add(0x00);
        }
        payload.AddRange(manual);
        payload.AddRange(filetime);
        payload.AddRange(tail);

        var blob = new List<byte>();
        blob.AddRange(prefix);
        blob.AddRange(timestamp);
        blob.AddRange(middle);
        blob.Add((byte)(payload.Count + 1));
        blob.AddRange(new byte[] { 0x43, 0x42, 0x01, 0x00 });
        blob.AddRange(payload);

        using (var key = Registry.CurrentUser.OpenSubKey(SubKey, true))
        {
            if (key == null) throw new Exception("Night Light registry key is not writable.");
            key.SetValue("Data", blob.ToArray(), RegistryValueKind.Binary);
        }
    }

    static void WriteUtf8(string text)
    {
        var bytes = new UTF8Encoding(false).GetBytes(text);
        try
        {
            using (var stdout = Console.OpenStandardOutput())
            {
                stdout.Write(bytes, 0, bytes.Length);
                stdout.Flush();
            }
        }
        catch
        {
            try { Console.Write(text); } catch { }
        }
    }

    static int Main(string[] args)
    {
        string action = args.Length > 0 ? args[0].ToLowerInvariant() : "status";
        try
        {
            switch (action)
            {
                case "status":
                    WriteUtf8(IsOn() ? ((char)0xF186).ToString() : ((char)0xF185).ToString());
                    break;
                case "statusplain":
                    WriteUtf8(IsOn() ? "on" : "off");
                    break;
                case "toggle":
                    SetState(!IsOn());
                    break;
                case "on":
                    SetState(true);
                    break;
                case "off":
                    SetState(false);
                    break;
                default:
                    try { Console.Error.WriteLine("usage: nightlight.exe [status|statusplain|toggle|on|off]"); } catch { }
                    return 2;
            }
            return 0;
        }
        catch (Exception ex)
        {
            try { Console.Error.WriteLine(ex.Message); } catch { }
            return 1;
        }
    }
}
