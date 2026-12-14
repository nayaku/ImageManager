using System.Runtime.InteropServices;

namespace ImageManager.Tools
{
    /// <summary>
    /// 复制图片到新的存储路径
    /// </summary>
    public static class FolderMigrator
    {
        /// <summary>
        /// 一个待复制的文件。
        /// </summary>
        public sealed class MigrationFile
        {
            public string FilePath { get; init; } = "";
            public long Length { get; init; }
        }

        private static bool CheckPath(string oldRoot, string newRoot, out string? errorMessage)
        {
            errorMessage = null;
            oldRoot = Path.GetFullPath(oldRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            newRoot = Path.GetFullPath(newRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.Equals(oldRoot, newRoot, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "新旧存储路径相同，不需要迁移。";
                return false;
            }
            string[] oldRoots = oldRoot.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
            string[] newRoots = newRoot.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);

            if (newRoots.StartsWith(oldRoots, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "新目录不能位于旧目录内部。";
                return false;
            }

            if (Directory.EnumerateFileSystemEntries(newRoot).Any())
            {
                errorMessage = "目标目录不为空，请选择空目录后再迁移。";
                return false;
            }

            if (HasWritePermission(newRoot) == false)
            {
                errorMessage = "目标目录没有写入权限，请选择有写入权限的目录后再迁移。";
                return false;
            }
            return true;
        }

        public static bool Copy(string oldRoot, string newRoot,
            ProcessProgress progress,
            out string? errorMessage,
            CancellationToken cancellationToken)
        {
            errorMessage = null;

            if (!CheckPath(oldRoot, newRoot, out errorMessage))
            {
                return false;
            }

            // 扫描文件列表
            progress.Report(new(0, "准备扫描需要复制的文件"));
            List<MigrationFile> files = [];
            foreach (string file in Directory.EnumerateFiles(oldRoot, "*", SearchOption.AllDirectories))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    errorMessage = "迁移已取消。";
                    return false;
                }

                files.Add(new MigrationFile
                {
                    FilePath = file,
                    Length = new FileInfo(file).Length
                });
                if (files.Count % 100 == 0)
                {
                    progress.Report(new(0, $"正在扫描需要复制的文件（已扫描 {files.Count} 个）"));
                }
            }

            // 确保磁盘空间足够
            if (!HasEnoughSpace(files, newRoot, out long totalRequiredBytes, out long availableSpace))
            {
                string availableSpaceStr = ReadableSizeTool.ToReadableSize(availableSpace);
                string totalRequiredBytesStr = ReadableSizeTool.ToReadableSize(totalRequiredBytes);
                errorMessage = $"目标磁盘可用空间不足。" +
                    $"可用空间: {availableSpaceStr}, 所需空间: {totalRequiredBytesStr}。";
                return false;
            }

            int done = 0;
            foreach (MigrationFile file in files)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    errorMessage = "迁移已取消。";
                    return false;
                }

                string relativePath = Path.GetRelativePath(oldRoot, file.FilePath);
                string destination = Path.Join(newRoot, relativePath);
                _ = Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file.FilePath, destination, overwrite: true);

                done++;
                double percent = done * 100d / files.Count;
                progress.Report(new(percent, $"正在复制（{done}/{files.Count}）"));
            }

            progress.Report(new(100, "复制完成"));
            return true;
        }

        /// <summary>
        /// 判断目录是否有写入权限
        /// </summary>
        /// <param name="folderPath"></param>
        /// <returns></returns>
        private static bool HasWritePermission(string folderPath)
        {
            string tempFile = Path.Combine(folderPath, $".write_test_{Guid.NewGuid():N}.tmp");

            try
            {
                using FileStream fs = new(
                    tempFile,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.DeleteOnClose);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
            finally
            {
                try
                {
                    if (File.Exists(tempFile))
                    {
                        File.Delete(tempFile);
                    }

                }
                catch
                {
                    // 忽略删除失败的异常
                }
            }
        }

        // 导入 Windows API 获取磁盘物理参数
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool GetDiskFreeSpace(
            string lpRootPathName,
            out uint lpSectorsPerCluster,
            out uint lpBytesPerSector,
            out uint lpNumberOfFreeClusters,
            out uint lpTotalNumberOfClusters);

        /// <summary>
        /// 获取指定路径所在分区的簇大小（字节）
        /// </summary>
        private static long GetClusterSize(string path)
        {
            string rootPath = Path.GetPathRoot(Path.GetFullPath(path))!;
            if (GetDiskFreeSpace(rootPath, out uint sectorsPerCluster, out uint bytesPerSector, out _, out _))
            {
                return (long)sectorsPerCluster * bytesPerSector;
            }
            // 获取失败时默认按 NTFS 常见 4KB 处理
            return 4096;
        }

        /// <summary>
        /// 判断目标目录是否有足够空间容纳所有源文件
        /// </summary>
        /// <param name="sourceFiles">待拷贝的文件路径集合</param>
        /// <param name="targetDirectory">目标文件夹路径</param>
        /// <param name="bufferBytes">预留安全缓冲空间（默认预留 50MB）</param>
        private static bool HasEnoughSpace(
            IEnumerable<MigrationFile> sourceFiles,
            string targetDirectory,
            out long totalRequiredBytes,
            out long availableSpace,
            long bufferBytes = 50 * 1024 * 1024)
        {
            string fullTargetPath = Path.GetFullPath(targetDirectory);
            string rootPath = Path.GetPathRoot(fullTargetPath)!;

            // 1. 获取目标驱动器信息
            DriveInfo drive = new(rootPath);
            if (!drive.IsReady)
            {
                throw new IOException($"目标驱动器 {rootPath} 未就绪。");
            }

            // 2. 获取目标磁盘的簇大小（常见为 4096 字节，exFAT/大容量盘可能更大）
            long clusterSize = GetClusterSize(rootPath);
            totalRequiredBytes = bufferBytes;

            // 3. 累加每个文件在目标磁盘上的实际占用空间
            foreach (MigrationFile file in sourceFiles)
            {
                FileInfo fi = new(file.FilePath);
                if (!fi.Exists)
                {
                    continue;
                }

                long fileSize = fi.Length;
                if (fileSize > 0)
                {
                    // 向上取整到最近的簇大小倍数
                    long sizeOnDisk = (fileSize + clusterSize - 1) / clusterSize * clusterSize;
                    totalRequiredBytes += sizeOnDisk;
                }
            }

            // 4. 对比可用空间（必须使用 AvailableFreeSpace 以考虑磁盘配额）
            availableSpace = drive.AvailableFreeSpace;
            return availableSpace >= totalRequiredBytes;
        }
    }
}
