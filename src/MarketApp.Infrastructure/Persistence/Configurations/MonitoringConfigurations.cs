using MarketApp.Domain.Entity.Monitoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace MarketApp.Infrastructure.Persistence.Configurations;
public sealed class AuditEventConfiguration:IEntityTypeConfiguration<AuditEvent>
{
 public void Configure(EntityTypeBuilder<AuditEvent> b){
 b.ToTable("AuditEvents");b.HasKey(x=>x.Id);b.Property(x=>x.ActorName).HasMaxLength(256);b.Property(x=>x.CorrelationId).HasMaxLength(128);
 b.Property(x=>x.EntityType).HasMaxLength(100);b.Property(x=>x.EntityId).HasMaxLength(200);b.Property(x=>x.Action).HasMaxLength(40);b.Property(x=>x.Severity).HasMaxLength(20);
 b.HasIndex(x=>new{x.OccurredAtUtc,x.Id});b.HasIndex(x=>new{x.ActorId,x.OccurredAtUtc});b.HasIndex(x=>new{x.BranchId,x.OccurredAtUtc});b.HasIndex(x=>new{x.EntityType,x.OccurredAtUtc});}
}
public sealed class NotificationOutboxConfiguration:IEntityTypeConfiguration<NotificationOutbox>
{
 public void Configure(EntityTypeBuilder<NotificationOutbox> b){b.ToTable("NotificationOutbox");b.HasKey(x=>x.Id);b.HasIndex(x=>x.AuditEventId).IsUnique();b.HasIndex(x=>new{x.CompletedAtUtc,x.NextAttemptAtUtc});b.Property(x=>x.LastErrorCode).HasMaxLength(80);b.HasOne<AuditEvent>().WithMany().HasForeignKey(x=>x.AuditEventId).OnDelete(DeleteBehavior.Restrict);}
}
public sealed class UserNotificationConfiguration:IEntityTypeConfiguration<UserNotification>
{
 public void Configure(EntityTypeBuilder<UserNotification> b){b.ToTable("UserNotifications");b.HasKey(x=>x.Id);b.HasIndex(x=>new{x.UserId,x.AuditEventId}).IsUnique();b.HasIndex(x=>new{x.UserId,x.CreatedAtUtc});b.Property(x=>x.Title).HasMaxLength(300);b.Property(x=>x.Severity).HasMaxLength(20);b.Property(x=>x.Link).HasMaxLength(200);b.HasOne<AuditEvent>().WithMany().HasForeignKey(x=>x.AuditEventId).OnDelete(DeleteBehavior.Restrict);}
}
public sealed class AuditReviewConfiguration:IEntityTypeConfiguration<AuditReview>
{
 public void Configure(EntityTypeBuilder<AuditReview> b){b.ToTable("AuditReviews");b.HasKey(x=>x.Id);b.HasIndex(x=>new{x.AuditEventId,x.CreatedAtUtc});b.Property(x=>x.Status).HasMaxLength(20);b.Property(x=>x.Note).HasMaxLength(1000);b.HasOne<AuditEvent>().WithMany().HasForeignKey(x=>x.AuditEventId).OnDelete(DeleteBehavior.Restrict);}
}
