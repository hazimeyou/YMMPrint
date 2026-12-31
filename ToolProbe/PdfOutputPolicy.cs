using System.IO;
using System.Text.RegularExpressions;

namespace YmmPrint.ToolProbe;

internal static class PdfOutputPolicy
{
    // The SDK gives us a file name, never the result of an overwrite prompt.
    // Plan for this particular object, or for exclusive creation, before capturing.
    internal static PdfDestination Inspect(string destination)
    {
        if (string.IsNullOrWhiteSpace(destination) || !Path.IsPathFullyQualified(destination) ||
            destination.StartsWith(@"\\?\") || destination.StartsWith(@"\\.\"))
            throw new ArgumentException("A full PDF path is required");
        var name = Path.GetFileName(destination);
        if (name.EndsWith('.') || name.EndsWith(' ') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:LPT|COM)[1-9¹²³]) *(?:\.|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new ArgumentException("Invalid PDF file name");
        var full = Path.GetFullPath(destination);
        if (!string.Equals(Path.GetExtension(full), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("PDF extension required");
        ValidateDirectory(full);
        FileAttributes attributes;
        try { attributes = File.GetAttributes(full); }
        catch (FileNotFoundException) { return new PdfDestination(full, null); }
        FileStamp.CheckAttributes(attributes);
        using var file = File.OpenHandle(full, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new PdfDestination(full, FileStamp.Read(file));
    }

    internal static void ValidateDirectory(string full)
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(full)!); dir is not null; dir = dir.Parent)
        {
            if (!dir.Exists) throw new DirectoryNotFoundException("Destination directory not found");
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked destination directory");
        }
    }
}

internal sealed record PdfDestination(string Path, FileStamp? Original)
{
    internal bool Exists => Original.HasValue;

    internal void Check(bool approved)
    {
        if (Exists && !approved) throw new InvalidOperationException(Texts.ConfirmReplace);
        if (PdfOutputPolicy.Inspect(Path) != this)
            throw new DestinationConflictException(new IOException("Destination changed"));
    }

    internal void Commit(string candidate, FileStamp validated, bool approved, CancellationToken token,
        Action<Exception>? cleanupFailure)
    {
        PdfOutputPolicy.ValidateDirectory(Path);
        if (Original is not { } expected)
        {
            FileStamp.CheckAttributes(File.GetAttributes(candidate));
            using var source = File.OpenHandle(candidate, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (FileStamp.Read(source) != validated) throw new InvalidDataException("Validated PDF changed");
            token.ThrowIfCancellationRequested();
            File.Move(candidate, Path, false);
            return;
        }
        if (!approved) throw new InvalidOperationException(Texts.ConfirmReplace);
        // Reject substitution after both the prompt and the potentially long PDF render.
        FileStamp.CheckAttributes(File.GetAttributes(Path));
        using var guard = File.OpenHandle(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
        if (FileStamp.Read(guard) != expected)
            throw new DestinationConflictException(new IOException("Destination changed before replacement"));

        // ReplaceFile can fail after renaming the original. Always ask for a private
        // recovery name. Never delete the original first or fall back to overwrite-copy.
        var backup = candidate + ".bak";
        if (File.Exists(backup) || Directory.Exists(backup)) throw new IOException("Backup collision");
        // ReplaceFile needs exclusive access to the replacement. Recheck its full
        // stamp immediately before handing off, then verify both names afterwards.
        if (FileStamp.At(candidate, FileShare.None) != validated) throw new InvalidDataException("Validated PDF changed");
        token.ThrowIfCancellationRequested();
        try { File.Replace(candidate, Path, backup, ignoreMetadataErrors: false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RestoreOriginal(backup, expected, ex);
            throw;
        }
        VerifyReplacement(backup, expected, validated, cleanupFailure);
    }

    private void RestoreOriginal(string backup, FileStamp expected, Exception failure)
    {
        try
        {
            if (File.Exists(backup))
            {
                RequireIdentity(backup, expected);
                File.Move(backup, Path, false);
            }
            // Exists also returns false on access errors. Only dismiss recovery
            // if the original is actually back at the requested name.
            RequireIdentity(Path, expected);
        }
        catch (Exception recovery) when (recovery is IOException or UnauthorizedAccessException)
        {
            throw new PdfRecoveryException(backup, new AggregateException(failure, recovery));
        }
    }

    private void VerifyReplacement(string backup, FileStamp expected, FileStamp validated,
        Action<Exception>? cleanupFailure)
    {
        try
        {
            // ReplaceFile accepts names, not handles. Keep the backup if either
            // name no longer identifies the file that we inspected before publication.
            RequireIdentity(Path, validated);
            RequireIdentity(backup, expected);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdfRecoveryException(backup, ex);
        }

        try { File.Delete(backup); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Publication already succeeded. Do not invite a second replacement.
            cleanupFailure?.Invoke(new PdfRecoveryException(backup, ex));
        }
    }

    private static void RequireIdentity(string path, FileStamp expected)
    {
        var actual = FileStamp.At(path, FileShare.ReadWrite | FileShare.Delete);
        if (!actual.SameObject(expected) || actual.Length != expected.Length || actual.Modified != expected.Modified)
            throw new IOException("Unexpected file after replacement");
    }
}

internal sealed class PdfRecoveryException(string backup, Exception cause)
    : IOException(Messages.Format(Texts.Recovery, backup), cause);
