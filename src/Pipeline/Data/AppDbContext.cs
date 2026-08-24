using System.Text;
using Microsoft.EntityFrameworkCore;
using Pipeline.Data.Entities;

namespace Pipeline.Data;

/// <summary>
/// The single EF Core context for the pipeline. All data access lives under
/// <c>Data/</c>; modules use this context's public surface and never build queries
/// themselves (CLAUDE.md engineering rule).
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Source> Sources => Set<Source>();
    public DbSet<Article> Articles => Set<Article>();
    public DbSet<Cluster> Clusters => Set<Cluster>();
    public DbSet<ClusterMember> ClusterMembers => Set<ClusterMember>();
    public DbSet<Summary> Summaries => Set<Summary>();
    public DbSet<ArticleEmbedding> ArticleEmbeddings => Set<ArticleEmbedding>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Guardrail (CLAUDE.md): NoTracking is the context default; write paths opt in
        // explicitly. The provider (UseNpgsql + UseVector) is supplied by the composition
        // root / design-time factory, not here.
        optionsBuilder.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("vector");

        modelBuilder.Entity<Source>(e =>
        {
            e.ToTable("sources");
            e.HasKey(s => s.Id);
            e.HasIndex(s => s.Key).IsUnique();
            e.Property(s => s.Key).HasMaxLength(64);
            e.Property(s => s.Name).HasMaxLength(256);
            e.Property(s => s.Homepage).HasMaxLength(2048);
            e.Property(s => s.Lang).HasMaxLength(8);
            e.Property(s => s.SourceType).HasMaxLength(16);
            e.Property(s => s.RssFeedUrl).HasMaxLength(2048);
            e.Property(s => s.TelegramChannel).HasMaxLength(128);
        });

        modelBuilder.Entity<Article>(e =>
        {
            e.ToTable("articles");
            e.HasKey(a => a.Id);
            e.HasIndex(a => a.Url).IsUnique();
            e.Property(a => a.Url).HasMaxLength(2048);
            e.Property(a => a.Lang).HasMaxLength(8);
            e.HasOne(a => a.Source)
                .WithMany(s => s.Articles)
                .HasForeignKey(a => a.SourceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Cluster>(e =>
        {
            e.ToTable("clusters");
            e.HasKey(c => c.Id);
        });

        modelBuilder.Entity<ClusterMember>(e =>
        {
            e.ToTable("cluster_members");
            e.HasKey(m => new { m.ClusterId, m.ArticleId });
            e.HasOne(m => m.Cluster)
                .WithMany(c => c.Members)
                .HasForeignKey(m => m.ClusterId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(m => m.Article)
                .WithMany(a => a.ClusterMemberships)
                .HasForeignKey(m => m.ArticleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Summary>(e =>
        {
            e.ToTable("summaries");
            e.HasKey(s => s.Id);
            e.Property(s => s.Lang).HasMaxLength(8);
            e.Property(s => s.ModelName).HasMaxLength(128);
            e.Property(s => s.Status)
                .HasMaxLength(16)
                .HasConversion(
                    v => v.ToString().ToLowerInvariant(),
                    v => Enum.Parse<SummaryStatus>(v, true));
            e.HasOne(s => s.Cluster)
                .WithMany(c => c.Summaries)
                .HasForeignKey(s => s.ClusterId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArticleEmbedding>(e =>
        {
            e.ToTable("article_embeddings");
            e.HasKey(x => x.ArticleId);
            e.Property(x => x.Model).HasMaxLength(128);
            e.Property(x => x.Embedding).HasColumnType("vector(1024)");
            // HNSW index serving the clustering kNN (cosine distance <=>).
            e.HasIndex(x => x.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops");
            e.HasOne(x => x.Article)
                .WithOne(a => a.Embedding)
                .HasForeignKey<ArticleEmbedding>(x => x.ArticleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Postgres-idiomatic snake_case column names, so the mandated raw-SQL hot paths
        // (article upsert ON CONFLICT, vector kNN) read without quoting every identifier.
        // Table names are set explicitly above; constraint/index names keep EF defaults.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }
        }
    }

    private static string ToSnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                var prevLower = i > 0 && !char.IsUpper(name[i - 1]);
                var nextLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                if (i > 0 && (prevLower || nextLower))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
