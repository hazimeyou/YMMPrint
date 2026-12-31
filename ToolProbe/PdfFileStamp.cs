using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace YmmPrint.ToolProbe;

// Timestamps alone would silently authorize a different file copied with the same mtime.
internal readonly record struct FileStamp(uint Volume, ulong Id, long Created, long Modified, long Changed, long Length)
{
    [StructLayout(LayoutKind.Sequential)]
    private struct HandleInfo
    {
        internal FileAttributes Attributes;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInfo
    {
        internal long Creation, Access, Write, Change;
        internal FileAttributes Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out HandleInfo info);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int type, out BasicInfo info, int size);

    internal static void CheckAttributes(FileAttributes attributes)
    {
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint |
            FileAttributes.ReadOnly | FileAttributes.Device)) != 0)
            throw new IOException("Not a writable regular file");
    }

    // ReplaceFile can change creation and change times when merging metadata.
    internal bool SameObject(FileStamp other) => Volume == other.Volume && Id == other.Id;

    internal static FileStamp At(string path, FileShare share = FileShare.Read)
    {
        CheckAttributes(File.GetAttributes(path));
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, share);
        return Read(handle);
    }

    internal static FileStamp Read(SafeFileHandle file)
    {
        const int fileBasicInfo = 0;
        if (!GetFileInformationByHandle(file, out var info) ||
            !GetFileInformationByHandleEx(file, fileBasicInfo, out var basic, Marshal.SizeOf<BasicInfo>()))
            throw new IOException("Cannot identify destination", new Win32Exception(Marshal.GetLastWin32Error()));
        CheckAttributes(info.Attributes);
        var index = ((ulong)info.IndexHigh << 32) | info.IndexLow;
        if (info.Links != 1 || index == 0 || basic.Change == 0)
            throw new IOException("Cannot safely replace linked or unidentified files");
        return new(info.Volume, index, basic.Creation, basic.Write, basic.Change,
            ((long)info.SizeHigh << 32) | info.SizeLow);
    }
}
