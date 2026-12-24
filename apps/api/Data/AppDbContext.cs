using Api.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentPermission> DocumentPermissions => Set<DocumentPermission>();
    public DbSet<DocumentUpdate> DocumentUpdates => Set<DocumentUpdate>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(u => u.DisplayName)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(u => u.AvatarUrl)
                .HasMaxLength(500);
        });

        builder.Entity<Document>(entity =>
        {
            entity.ToTable("documents", t =>
            {
                t.HasCheckConstraint(
                    "CK_documents_public_role",
                    "(visibility = 0 AND public_role = 0) OR (visibility = 1 AND public_role IN (1, 2))");
            });

            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).HasColumnName("id");
            entity.Property(d => d.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(d => d.OwnerId).HasColumnName("owner_id").IsRequired();
            entity.Property(d => d.Visibility).HasColumnName("visibility").HasConversion<short>();
            entity.Property(d => d.PublicRole).HasColumnName("public_role").HasConversion<short>();
            entity.Property(d => d.YjsSnapshot).HasColumnName("yjs_snapshot");
            entity.Property(d => d.SnapshotSeq).HasColumnName("snapshot_seq");
            entity.Property(d => d.CreatedAt).HasColumnName("created_at");
            entity.Property(d => d.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(d => d.Owner)
                .WithMany(u => u.OwnedDocuments)
                .HasForeignKey(d => d.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(d => new { d.OwnerId, d.UpdatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("IX_documents_owner_id_updated_at");
        });

        builder.Entity<DocumentPermission>(entity =>
        {
            entity.ToTable("document_permissions", t =>
            {
                t.HasCheckConstraint("CK_document_permissions_role", "role IN (1, 2)");
            });

            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id).HasColumnName("id");
            entity.Property(p => p.DocumentId).HasColumnName("document_id").IsRequired();
            entity.Property(p => p.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(p => p.Role).HasColumnName("role").HasConversion<short>();
            entity.Property(p => p.GrantedById).HasColumnName("granted_by_id");
            entity.Property(p => p.CreatedAt).HasColumnName("created_at");

            entity.HasOne(p => p.Document)
                .WithMany(d => d.Permissions)
                .HasForeignKey(p => p.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(p => p.User)
                .WithMany(u => u.DocumentPermissions)
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(p => p.GrantedBy)
                .WithMany()
                .HasForeignKey(p => p.GrantedById)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(p => new { p.DocumentId, p.UserId })
                .IsUnique()
                .HasDatabaseName("UQ_document_permissions_doc_user");

            entity.HasIndex(p => p.UserId)
                .HasDatabaseName("IX_document_permissions_user_id");
        });

        builder.Entity<DocumentUpdate>(entity =>
        {
            entity.ToTable("document_updates");

            entity.HasKey(u => u.Id);
            entity.Property(u => u.Id).HasColumnName("id").UseIdentityAlwaysColumn();
            entity.Property(u => u.DocumentId).HasColumnName("document_id").IsRequired();
            entity.Property(u => u.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(u => u.UpdateData).HasColumnName("update_data").IsRequired();
            entity.Property(u => u.CreatedAt).HasColumnName("created_at");

            entity.HasOne(u => u.Document)
                .WithMany(d => d.Updates)
                .HasForeignKey(u => u.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(u => u.ActorUser)
                .WithMany()
                .HasForeignKey(u => u.ActorUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(u => new { u.DocumentId, u.Id })
                .HasDatabaseName("IX_document_updates_doc_id_seq");
        });
    }
}

