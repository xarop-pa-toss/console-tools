using System;
using System.Collections.Generic;
using System.Text;

namespace MotorDArranque.Tui
{
    internal static class AppPaths
    {
        public static readonly string AppDirInUserTemp = Path.Combine(Path.GetTempPath(), "MotorDArranque");
        public static readonly string LogPath = Path.Combine(Path.GetTempPath(), "MotorDArranque");
        public static readonly string InstallRoot = String.Empty;
    }
}
