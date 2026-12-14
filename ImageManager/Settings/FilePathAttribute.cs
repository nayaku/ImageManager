using System.ComponentModel.DataAnnotations;
using System.Security;

namespace ImageManager.Settings
{
    /// <summary>
    /// 路径类型。
    /// </summary>
    public enum SettingsPathKind
    {
        Folder,
        File
    }

    /// <summary>
    /// 校验路径
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class FilePathAttribute : ValidationAttribute
    {
        /// <summary>
        /// 路径类型
        /// </summary>
        public SettingsPathKind Kind { get; }

        /// <summary>
        /// 是否要求路径已经存在。
        /// </summary>
        public bool MustExist { get; set; }

        public FilePathAttribute(SettingsPathKind kind)
        {
            Kind = kind;
        }

        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            if (value is not string text || string.IsNullOrWhiteSpace(text))
            {
                return Error("路径不能为空");
            }

            if (text.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return Error("路径包含非法字符");
            }

            try
            {
                if (Kind == SettingsPathKind.Folder)
                {
                    if (File.Exists(text))
                    {
                        return Error("路径指向的是文件");
                    }

                    if (!Directory.Exists(text))
                    {
                        if (MustExist)
                        {
                            return Error("目录不存在");
                        }

                        _ = Directory.CreateDirectory(text);
                    }
                }
                else
                {
                    if (Directory.Exists(text))
                    {
                        return Error("路径指向的是目录");
                    }

                    if (!File.Exists(text) && MustExist)
                    {
                        return Error("文件不存在");
                    }

                    string? parent = Path.GetDirectoryName(text);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        if (!Directory.Exists(parent))
                        {
                            _ = Directory.CreateDirectory(parent);
                        }
                    }
                }
            }
            catch (Exception ex) when (
                ex is UnauthorizedAccessException
                or SecurityException
                or IOException
                or ArgumentException
                or NotSupportedException)
            {
                return Error("路径无效或没有写入权限");
            }
            return ValidationResult.Success;
        }

        private ValidationResult Error(string fallback)
        {
            return new(ErrorMessage ?? fallback);
        }
    }
}
