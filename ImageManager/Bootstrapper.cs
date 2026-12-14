using ImageManager.Data;
using ImageManager.Data.Model;
using ImageManager.Migrations;
using ImageManager.Settings;
using ImageManager.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StyletIoC;

namespace ImageManager
{
    public class Bootstrapper : Bootstrapper<RootViewModel>
    {
        protected override void ConfigureIoC(IStyletIoCBuilder builder)
        {
            UserSettingsData userSettingData = UserSettingsData.Default;
            _ = builder.Bind<UserSettingsData>().ToInstance(userSettingData);
            _ = builder.Bind<TempStateData>().ToInstance(TempStateData.Default);

            // 准备数据库
            using ImageContext context = new();
            IMigrator migrator = context.GetService<IMigrator>();
            foreach (string migration in context.Database.GetPendingMigrations())
            {
                migrator.MigrateEx(migration, context);
            }
            // 为每个窗体都配置一个DB上下文
            _ = builder.Bind<ImageContext>()
                .ToFactory(container => new ImageContext());


            // 清理
            _ = Task.Run(() =>
            {
                // 解决SQLite并发处理的问题
                using ImageContext context = new();
                // 清理待删除文件
                if (userSettingData.WaitToDeleteFiles != null)
                {
                    foreach (string file in userSettingData.WaitToDeleteFiles)
                    {
                        if (File.Exists(file))
                        {
                            File.Delete(file);
                        }
                    }
                    userSettingData.WaitToDeleteFiles = null;
                }
                // 清理临时文件夹
                foreach (string file in Directory.GetFiles(userSettingData.TempFolderPath))
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }
                // 清理0引用的标签
                if (userSettingData.ClearUnUsedLabel)
                {
                    List<Label> labels = context.Labels.Where(x => x.Num == 0).ToList();
                    context.Labels.RemoveRange(labels);
                    _ = context.SaveChanges();
                }
            });
        }
    }
}
