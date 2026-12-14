using System.Management;
using System.Security.Cryptography;
using System.Text;
using ImageManager.Logging;

namespace ImageManager.Tools
{
    public static class Machine
    {
        private static readonly Lazy<string> _machineCode = new(ComputeMachineCode);

        /// <summary>
        /// 机器码（缓存，WMI 查询较慢）
        /// </summary>
        public static string GetMachineCode()
        {
            return _machineCode.Value;
        }

        private static string ComputeMachineCode()
        {
            string cpuId = GetCpuId();
            string boardId = GetBoardId();
            string hdId = GetHDId();
            string rawCode = $"{cpuId}-{boardId}-{hdId}";
            byte[] hashBytes = MD5.HashData(Encoding.UTF8.GetBytes(rawCode));

            StringBuilder sb = new();
            foreach (byte b in hashBytes)
            {
                _ = sb.Append(b.ToString("X2"));
            }
            return sb.ToString();
        }

        /// <summary>
        /// 获取CPU序列号
        /// </summary>
        /// <returns></returns>
        public static string GetCpuId()
        {
            try
            {
                using ManagementObjectSearcher searcher = new("select ProcessorId from Win32_Processor");
                using ManagementObjectCollection collection = searcher.Get();
                foreach (ManagementBaseObject? item in collection)
                {
                    return item["ProcessorId"]?.ToString()?.Trim() ?? "";
                }
            }
            catch (Exception ex)
            {
                LoggerFactory.GetLogger(nameof(Machine)).Log(LogLevel.Error, $"获取CPU ID失败: {ex.Message}");
            }
            return string.Empty;
        }

        /// <summary>
        /// 获取主板编号
        /// </summary>
        /// <returns></returns>
        public static string GetBoardId()
        {
            try
            {
                using ManagementObjectSearcher searcher = new("SELECT UUID FROM Win32_ComputerSystemProduct");
                using ManagementObjectCollection collection = searcher.Get();
                foreach (ManagementBaseObject? item in collection)
                {
                    return item["UUID"]?.ToString()?.Trim() ?? "";
                }
            }
            catch (Exception ex)
            {
                LoggerFactory.GetLogger(nameof(Machine)).Log(LogLevel.Error, $"获取主板ID失败: {ex.Message}");
            }
            return string.Empty;
        }

        /// <summary>
        /// 获取系统盘所在物理硬盘的序列号
        /// </summary>
        public static string GetHDId()
        {
            try
            {
                // "C:"
                string systemDrive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');

                // 盘符 → 分区，取分区所在磁盘的索引
                using ManagementObjectSearcher partSearcher = new(
                    $"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{systemDrive}'}} " +
                    "WHERE AssocClass = Win32_LogicalDiskToPartition");
                using ManagementObjectCollection partCollection = partSearcher.Get();
                foreach (ManagementBaseObject? partition in partCollection)
                {
                    object diskIndex = partition["DiskIndex"];

                    // 磁盘索引 → 物理盘序列号
                    using ManagementObjectSearcher diskSearcher = new(
                        $"select SerialNumber from Win32_DiskDrive where Index = {diskIndex}");
                    using ManagementObjectCollection diskCollection = diskSearcher.Get();
                    foreach (ManagementBaseObject? disk in diskCollection)
                    {
                        return disk["SerialNumber"]?.ToString()?.Trim() ?? "";
                    }
                }
            }
            catch (Exception ex)
            {
                LoggerFactory.GetLogger(nameof(Machine)).Log(LogLevel.Error, $"获取硬盘ID失败: {ex.Message}");
            }
            return string.Empty;
        }

        public static string GetOperatingSystem()
        {
            try
            {
                using ManagementObjectSearcher searcher = new("select Caption from Win32_OperatingSystem");
                using ManagementObjectCollection collection = searcher.Get();
                foreach (ManagementBaseObject? item in collection)
                {
                    return item["Caption"]?.ToString()?.Trim() ?? "";
                }
            }
            catch (Exception ex)
            {
                LoggerFactory.GetLogger(nameof(Machine)).Log(LogLevel.Error, $"获取操作系统失败: {ex.Message}");
            }
            return string.Empty;
        }
    }
}
