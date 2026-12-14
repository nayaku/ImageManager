using System.Drawing;
using System.Text;
using FreeImageAPI;
using ImageManager.Data;
using ImageManager.Data.Model;
using Microsoft.EntityFrameworkCore.Migrations;
using Shipwreck.Phash;
using Shipwreck.Phash.Bitmaps;

#nullable disable

namespace ImageManager.Migrations
{
    /// <inheritdoc />
    public partial class UpdatePictureHash : MigrationCustom<ImageContext>
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            _ = migrationBuilder.AlterColumn<byte[]>(
                name: "WeakHash",
                table: "Pictures",
                type: "BLOB",
                nullable: false,
                defaultValue: new byte[0],
                oldClrType: typeof(ulong),
                oldType: "INTEGER",
                oldNullable: true);

            _ = migrationBuilder.AlterColumn<byte[]>(
                name: "Hash",
                table: "Pictures",
                type: "BLOB",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "TEXT");
        }
        public override void PostUp(ImageContext context)
        {
            base.PostUp(context);
            // 更新图片的Hash
            foreach (Picture picture in context.Pictures)
            {
                // md5
                string md5String = Encoding.ASCII.GetString(picture.Hash);
                byte[] md5 = Convert.FromHexString(md5String);
                picture.Hash = md5;

                // phash
                string filePath = Path.Join(picture.ImageFolderPath, picture.Path);
                FREE_IMAGE_FORMAT fif = FreeImageAPI.FREE_IMAGE_FORMAT.FIF_UNKNOWN;
                using Bitmap bitmap = FreeImageAPI.FreeImage.LoadBitmap(filePath, FreeImageAPI.FREE_IMAGE_LOAD_FLAGS.DEFAULT, ref fif);
                // 相似判断
                byte[] phash = ImagePhash.ComputeDigest(bitmap.ToLuminanceImage()).Coefficients;
                picture.WeakHash = phash;
            }
            _ = context.SaveChanges();
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new System.NotImplementedException();
            //migrationBuilder.AlterColumn<ulong>(
            //    name: "WeakHash",
            //    table: "Pictures",
            //    type: "INTEGER",
            //    nullable: true,
            //    oldClrType: typeof(byte[]),
            //    oldType: "BLOB");

            //migrationBuilder.AlterColumn<string>(
            //    name: "Hash",
            //    table: "Pictures",
            //    type: "TEXT",
            //    nullable: false,
            //    oldClrType: typeof(byte[]),
            //    oldType: "BLOB");
        }
    }
}
