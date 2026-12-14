namespace ImageManager.Tools
{
    public static class ReadableSizeTool
    {
        private static readonly string[] SizeSuffixes = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];

        /// <summary>
        /// 将字节数转换为人类可读的友好格式（如 1.5 MB）
        /// </summary>
        /// <param name="bytes">字节数</param>
        public static string ToReadableSize(long bytes)
        {
            if (bytes == 0)
            {
                return "0 B";
            }

            long value = bytes;

            int unitIndex = 0;
            while (value >= 1024 && unitIndex < SizeSuffixes.Length - 1)
            {
                value /= 1024;
                unitIndex++;
            }

            string formattedValue = value.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);

            return formattedValue + SizeSuffixes[unitIndex];
        }
    }
}
