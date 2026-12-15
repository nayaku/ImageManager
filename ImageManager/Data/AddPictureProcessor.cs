using System.Security;
using ImageManager.Data.Model;
using ImageManager.Logging;
using ImageManager.Settings;

namespace ImageManager.Data
{
    public class AddPictureProcessor(UserSettingsData userSettingData, ImageContext context)
    {
        private readonly Logger _logger = LoggerFactory.GetLogger(nameof(AddPictureProcessor));
        /// <summary>
        /// 预计外部存档中图片的数量
        /// </summary>
        private const int EstimatedArchiveEntryCount = 100;
        private readonly UserSettingsData _userSettingData = userSettingData;
        private readonly ImageContext _context = context;
        private int _notPictureNum = 0;
        private int _errorNum = 0;
        private int _archiveNum = 0;
        private readonly List<string> _pictureFiles = [];

        public AddPictureProcessorResult? Process(List<string> dirFiles,
            ProcessProgress progress,
            CancellationToken cancellationToken)
        {
            // 先遍历一遍，把文件都找出来
            // 然后遍历文件，找出受支持格式的图片
            foreach (string dirFile in dirFiles)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }

                CollectFiles(dirFile, progress, cancellationToken);
            }

            // 遍历文件，读取图片
            List<Picture> pictures = ProcessFiles(progress, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                Cleanup(pictures, _pictureFiles.Count, progress);
                return null;
            }
            AddPictureProcessorResult result = new()
            {
                Pictures = pictures,
                NotPictureNum = _notPictureNum,
                ErrorNum = _errorNum,
                ArchiveNum = _archiveNum
            };
            return result;
        }

        private void CollectFiles(string currentPath,
            ProcessProgress progress, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (File.Exists(currentPath))
            {
                // 如果是文件，直接添加
                _pictureFiles.Add(currentPath);
                return;
            }
            progress.Report((0, $"正在查找{currentPath}下的文件..."));
            try
            {
                foreach (string file in Directory.EnumerateFiles(currentPath))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    CollectFiles(file, progress, cancellationToken);
                }
            }
            catch (Exception ex) when (ex is PathTooLongException
                or SecurityException
                or UnauthorizedAccessException)
            {
                // 跳过
            }
        }

        private List<Picture> ProcessFiles(ProcessProgress progress, CancellationToken cancellationToken)
        {
            List<Picture> pictures = [];
            _archiveNum = _pictureFiles.Count(p => p.EndsWith(PictureDataArchive.Extension,
                StringComparison.OrdinalIgnoreCase));
            // 推测最大的文件数
            int estimatedFileCount = _pictureFiles.Count - _archiveNum
                + (_archiveNum * EstimatedArchiveEntryCount);

            int count = 0;
            PictureFactory pictureFactory = new(_userSettingData, _context);
            // 遍历文件
            foreach (string file in _pictureFiles)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return pictures;
                }

                progress.Report((count / (double)estimatedFileCount * 100, $"正在处理{file}..."));

                try
                {
                    if (PictureDataArchive.IsPictureDataArchiveFile(file))
                    {
                        PictureDataArchive pictureDataArchive = new(_userSettingData, _context, file);
                        Progress<(double progress, string text)> progressInner = new((info) =>
                        {
                            double newProgress = ((info.progress * EstimatedArchiveEntryCount) + count)
                                / estimatedFileCount * 100.0;
                            string text = $"正在处理{file}...";
                            progress.Report((newProgress, text));
                        });
                        List<Picture> picturesInner = pictureDataArchive.Load(progressInner,
                            pictures.AsReadOnly(),
                            cancellationToken);
                        pictures.AddRange(picturesInner);
                        // 计数
                        count += picturesInner.Count;
                        // 重新计算预计总文件数
                        estimatedFileCount = estimatedFileCount - EstimatedArchiveEntryCount + picturesInner.Count;
                    }
                    else if (PictureFactory.IsPictureFile(file))
                    {
                        Picture picture = pictureFactory.CreateTempPicture(file, pictures.AsReadOnly(), false);
                        pictures.Add(picture);
                        count += 1;
                    }
                    else
                    {
                        _notPictureNum++;
                        _logger.Error($"文件{file}不是图片文件");
                    }
                }
                catch (Exception)
                {
                    _errorNum++;
                    _logger.Error($"文件{file}处理时发生错误");
                }
            }
            return pictures;
        }

        private void Cleanup(List<Picture> pictures, int FileCount, ProcessProgress progress)
        {
            for (int i = pictures.Count - 1; i >= 0; i--)
            {
                Picture picture = pictures[i];
                progress.Report((100.0 * i / FileCount, $"正在清理{picture.Path}..."));
            }
        }

        public readonly record struct AddPictureProcessorResult(
            List<Picture> Pictures,
            int NotPictureNum,
            int ErrorNum,
            int ArchiveNum);
    }
}
