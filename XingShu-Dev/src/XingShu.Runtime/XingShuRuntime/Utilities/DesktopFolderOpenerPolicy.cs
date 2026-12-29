using System;
using System.IO;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Pure path normalization policy for opening local folders from inside the game.
/// Kept free of engine references so standalone unit tests can verify Windows/POSIX formatting directly.
/// </summary>
internal static class DesktopFolderOpenerPolicy
{
    /// <summary>
    /// Formats an existing local folder path for Unity's <c>Application.OpenURL</c>.
    /// On Windows IL2CPP, <c>Process.Start</c> is stubbed out and two-slash <c>file://E:/...</c>
    /// fails on drive letters and spaces (such as <c>Astral Party</c>). Returning the native Windows
    /// backslash path routes directly through <c>ShellExecuteW(NULL, L"open", path, ...)</c> into Explorer.
    /// </summary>
    internal static string PrepareOpenTarget(string path, bool isWindows)
    {
        if (string.IsNullOrEmpty(path)) return "";
        string trimmed = path.Trim();
        if (trimmed.Length == 0) return "";
        if (isWindows)
        {
            string normalized = trimmed.Replace('/', '\\');
            while (normalized.Length > 3 && normalized.EndsWith("\\", StringComparison.Ordinal))
            {
                normalized = normalized.Substring(0, normalized.Length - 1);
            }
            if (normalized.Length == 2 && normalized[1] == ':')
            {
                normalized += "\\";
            }
            return normalized;
        }
        try
        {
            string full = Path.GetFullPath(trimmed);
            return new Uri(full).AbsoluteUri;
        }
        catch
        {
            string norm = trimmed.Replace('\\', '/');
            return norm.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
                ? norm
                : "file://" + (norm.StartsWith("/", StringComparison.Ordinal) ? "" : "/") + Uri.EscapeUriString(norm);
        }
    }
}
