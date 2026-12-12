namespace ImageManager.Tools
{
    public static class AppPaths
    {
        /// <summary>
        /// 软件目录：配置、数据库和 StorePath 的基准目录。
        /// </summary>
        public static string RootDir { get; } = AppContext.BaseDirectory;

        /// <summary>
        /// 用户数据根目录：%LocalAppData%\ImageManager，用于日志与崩溃包。
        /// </summary>
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.Create),
            "ImageManager");

        /// <summary>
        /// 日志目录
        /// </summary>
        public static readonly string LogDir = Path.Combine(DataDir, "Logs");

        /// <summary>
        /// 崩溃包目录
        /// </summary>
        public static readonly string CrashDir = Path.Combine(DataDir, "Crashes");

        /// <summary>
        /// 在软件目录内用相对路径，否则用绝对路径。
        /// </summary>
        public static string ResolvePath(string path)
        {
            var targetPath = Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var rootPath = RootDir
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            var targetRoots = targetPath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
            var rootRoots = rootPath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);

            if (targetRoots.StartsWith(rootRoots, StringComparison.OrdinalIgnoreCase))
                return Path.GetRelativePath(rootPath, targetPath);
            return path;
        }
    }
}
