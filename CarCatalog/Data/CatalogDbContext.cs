using CarCatalog.Models;
using Microsoft.EntityFrameworkCore;

namespace CarCatalog.Data;

public class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Mark> Marks => Set<Mark>();
    public DbSet<CarModel> Models => Set<CarModel>();
    public DbSet<Generation> Generations => Set<Generation>();
    public DbSet<Configuration> Configurations => Set<Configuration>();
    public DbSet<Car> Cars => Set<Car>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<CarModel>().HasOne(x => x.Mark).WithMany(x => x.Models).HasForeignKey(x => x.MarkId);
        b.Entity<Generation>().HasOne(x => x.Model).WithMany(x => x.Generations).HasForeignKey(x => x.ModelId);
        b.Entity<Configuration>().HasOne(x => x.Generation).WithMany(x => x.Configurations).HasForeignKey(x => x.GenerationId);
        b.Entity<Car>().HasOne(x => x.Configuration).WithMany(x => x.Cars).HasForeignKey(x => x.ConfigurationId);
        b.Entity<Car>().HasIndex(x => x.Power);
        b.Entity<Car>().HasIndex(x => x.PriceFrom);
    }
}
