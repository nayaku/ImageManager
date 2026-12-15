using System.Collections.ObjectModel;
using System.Drawing;
using System.Security.Cryptography;
using FreeImageAPI;
using ImageManager.Data.Model;
using ImageManager.Settings;
using Shipwreck.Phash;
using Shipwreck.Phash.Bitmaps;

namespace ImageManager.Data
{
    public class PictureFactory(UserSettingsData userSettingData, ImageContext context)
    {
        /// <summary>
        /// 添加临时图片
        /// </summary>
        /// <param name="context"></param>
        /// <param name="filePath"></param>
        /// <param name="tempPictures"></param>
        /// <param name="deleteSourceFile">删除源文件</param>
        /// <returns></returns>
        /// <exception cref="ImageFormatException">文件格式不支持</exception>
        public Picture CreateTempPicture(string filePath, ReadOnlyCollection<Picture>? tempPictures = null,
            bool deleteSourceFile = false)
        {
            byte[] md5;
            FREE_IMAGE_FORMAT fif;
            FIBITMAP fibitmap;
            using (FileStream fs = File.OpenRead(filePath))
            using (BufferedStream reader = new(fs, 16 * 1024 * 1024)) //16MB
            {

                // 判断是否为可读格式
                fif = FreeImage.GetFIFFromFilename(filePath);
                if (fif == FREE_IMAGE_FORMAT.FIF_UNKNOWN)
                {
                    if (fif == FREE_IMAGE_FORMAT.FIF_UNKNOWN)
                    {
                        throw new UnsupportedImageFormatException("图片格式不支持！");
                    }
                }

                if (!FreeImage.FIFSupportsReading(fif))
                {
                    throw new UnsupportedImageFormatException("图片格式不支持读取！");
                }

                // 读取图片
                reader.Seek(0, SeekOrigin.Begin);
                fibitmap = FreeImage.LoadFromStream(reader, FREE_IMAGE_LOAD_FLAGS.DEFAULT, ref fif);
                if (fibitmap.IsNull)
                {
                    throw new UnsupportedImageFormatException("FreeImage 无法解码图片数据");
                }
                // 读取md5
                reader.Seek(0, SeekOrigin.Begin);
                md5 = MD5.HashData(reader);
            }

            int width = (int)FreeImage.GetWidth(fibitmap);
            int height = (int)FreeImage.GetHeight(fibitmap);
            // 判断是否为位图
            if (FreeImage.GetImageType(fibitmap) != FREE_IMAGE_TYPE.FIT_BITMAP)
            {
                FIBITMAP newBitmap = FreeImage.ConvertToType(fibitmap, FREE_IMAGE_TYPE.FIT_BITMAP, true);
                FreeImage.Unload(fibitmap);
                fibitmap = newBitmap;
            }
            // 转换为GDI+图片
            using Bitmap bitmap = FreeImage.GetBitmap(fibitmap);
            FreeImage.Unload(fibitmap);

            // 相同图片判断
            List<Picture> samePictures = [];
            Picture? samePicture = context.Pictures.Where(p => p.Hash.SequenceEqual(md5)).SingleOrDefault();
            if (samePicture != null)
            {
                samePictures.Add(samePicture);
            }

            if (tempPictures != null)
            {
                samePictures.AddRange(tempPictures.Where(p => p.Hash.SequenceEqual(md5)).ToList());
            }

            // 相似判断
            byte[] phash = ImagePhash.ComputeDigest(bitmap.ToLuminanceImage()).Coefficients;
            List<Picture> similarPictures = [];
            if (userSettingData.EnableSimilarPictureCheck)
            {
                similarPictures.AddRange(context.Pictures.AsEnumerable().Where(
                    p => ImagePhash.GetCrossCorrelation(p.WeakHash, phash) > userSettingData.SimilarityThreshold
                    ));
                if (tempPictures != null)
                {
                    similarPictures.AddRange(tempPictures.Where(
                        p => ImagePhash.GetCrossCorrelation(p.WeakHash, phash) > userSettingData.SimilarityThreshold
                        ));
                }
            }

            // 保存到临时文件夹
            string saveFileName;
            do
            {
                string md5String = Convert.ToBase64String(md5).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                saveFileName = $"{md5String}{Random.Shared.Next()}";
            } while (File.Exists(Path.Join(userSettingData.TempFolderPath, saveFileName + Path.GetExtension(filePath))));

            string tempFilePath = Path.Join(userSettingData.TempFolderPath, saveFileName + Path.GetExtension(filePath));
            if (deleteSourceFile)
            {
                File.Move(filePath, tempFilePath);
            }
            else
            {
                File.Copy(filePath, tempFilePath);
            }

            string? thumbFileName = null;
            // 生成缩略图
            // 如果过宽或者格式不支持，生成缩略图
            if (width > userSettingData.ThumbnailWidth || !(
                fif == FREE_IMAGE_FORMAT.FIF_BMP
                || fif == FREE_IMAGE_FORMAT.FIF_JPEG
                || fif == FREE_IMAGE_FORMAT.FIF_PNG
                || fif == FREE_IMAGE_FORMAT.FIF_TIFF
                || fif == FREE_IMAGE_FORMAT.FIF_GIF
                || fif == FREE_IMAGE_FORMAT.FIF_ICO
                || fif == FREE_IMAGE_FORMAT.FIF_TIFF))
            {
                thumbFileName = saveFileName + "_s.png";
                if (width > userSettingData.ThumbnailWidth)
                {
                    int targetWidth = userSettingData.ThumbnailWidth;
                    int targetHeight = bitmap.Height * targetWidth / bitmap.Width;
                    using Image thumb = bitmap.GetThumbnailImage(targetWidth, targetHeight, () => false, IntPtr.Zero); //ImageUtility.Resize(bitmap, targetWidth);
                    thumb.Save(Path.Join(userSettingData.TempFolderPath, thumbFileName));
                }
                else
                {
                    bitmap.Save(Path.Join(userSettingData.TempFolderPath, thumbFileName));
                }
            }

            // 判断是否接受
            bool accept = false;
            if (samePictures.Count != 0)
            {
                accept = false;
            }
            else if (similarPictures.Count != 0)
            {
                accept = false;// TODO 如果存在更加清晰的图片应该为更新替换，目前还没有更新替换功能
            }
            else
            {
                accept = true;
            }

            // 生成Picture数据
            string dirPath = UserSettingsData.Default.TempFolderPath;
            if (!Path.IsPathRooted(dirPath))
            {
                dirPath = Path.Join(AppDomain.CurrentDomain.BaseDirectory, dirPath);
            }

            Picture picture = new(false)
            {
                Title = Path.GetFileNameWithoutExtension(filePath),
                Path = saveFileName + Path.GetExtension(filePath),
                ThumbnailPath = thumbFileName,
                Width = width,
                Height = height,
                Hash = md5,
                WeakHash = phash,
                SamePicture = samePictures,
                SimilarPictures = similarPictures,
                ImageFolderPath = dirPath,
                AcceptToAdd = accept,
            };
            return picture;
        }

        public static bool IsPictureFile(string filePath)
        {
            FREE_IMAGE_FORMAT fif = FreeImage.GetFileType(filePath, 0);
            if (fif == FREE_IMAGE_FORMAT.FIF_UNKNOWN)
            {
                fif = FreeImage.GetFIFFromFilename(filePath);
                if (fif == FREE_IMAGE_FORMAT.FIF_UNKNOWN)
                {
                    return false;
                }
            }
            return FreeImage.FIFSupportsReading(fif);
        }
    }

    ///<summary>
    ///图片格式不支持
    ///</summary>
    public class UnsupportedImageFormatException : Exception
    {
        public UnsupportedImageFormatException() : base("不支持的图片格式。") { }
        public UnsupportedImageFormatException(string message) : base(message) { }
        public UnsupportedImageFormatException(string message, Exception inner) : base(message, inner) { }
    }
}
