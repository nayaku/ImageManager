using HandyControl.Tools.Extension;
using ImageManager.Data.Model;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Data
{
    public class ImageContext : DbContext
    {
        public ImageContext()
        {
        }
        public DbSet<Picture> Pictures { get; set; }
        public DbSet<Label> Labels { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            _ = modelBuilder.Entity<Picture>()
                .HasMany(p => p.Labels)
                .WithMany();
            _ = modelBuilder.Entity<Picture>()
                .Property(p => p.AddTime)
                .HasDefaultValueSql("datetime('now','localtime')");
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            _ = optionsBuilder
                .UseLazyLoadingProxies()
                .UseSqlite("Data Source=Image.db");
        }
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            Dictionary<Label, int> pictureLabelRefCount = [];
            ChangeTracker.Entries<Dictionary<string, object>>()
                .Where(e => e.State is EntityState.Added or EntityState.Deleted)
                .ForEach(e =>
                {
                    int labelId = (int)e.CurrentValues["LabelsId"];
                    Label label = ChangeTracker.Entries<Label>().Single(le => (int)le.CurrentValues["Id"] == labelId).Entity;
                    label.Num += e.State == EntityState.Added ? 1 : -1;
                });
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
    }
}
