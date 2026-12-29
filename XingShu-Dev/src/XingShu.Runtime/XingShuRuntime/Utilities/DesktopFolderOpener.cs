using System;
using System.IO;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Opens local desktop directories via <see cref="Application.OpenURL"/> (zero <c>Process.Start</c>,
/// zero P/Invoke) so it works reliably under Windows IL2CPP with spaces and CJK characters in paths.
/// </summary>
internal static class DesktopFolderOpener
{
    internal static bool TryOpenFolder(string path, out string error)
    {
        error = null;
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(path.Trim()))
        {
            error = "目录路径为空";
            return false;
        }
        try
        {
            string full = Path.GetFullPath(path.Trim());
            if (!Directory.Exists(full))
            {
                Directory.CreateDirectory(full);
            }
            if (!Directory.Exists(full))
            {
                error = "无法创建或访问目录";
                return false;
            }
            bool isWindows = Application.platform == RuntimePlatform.WindowsPlayer
                || Application.platform == RuntimePlatform.WindowsEditor
                || Path.DirectorySeparatorChar == '\\';
            string target = DesktopFolderOpenerPolicy.PrepareOpenTarget(full, isWindows);
            if (string.IsNullOrEmpty(target))
            {
                error = "无效的目录路径";
                return false;
            }
            Application.OpenURL(target);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
