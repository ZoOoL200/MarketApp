using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Monitoring;
public sealed record NotificationDto(Guid Id,Guid AuditEventId,string Title,string Severity,string Link,DateTime CreatedAtUtc,DateTime? ReadAtUtc,DateTime? AcknowledgedAtUtc,DateTime? ArchivedAtUtc);
public sealed record NotificationCounts(int Unread,int Unacknowledged);
public sealed record NotificationReadAllResult(int Marked);
public sealed record AuditDto(Guid Id,DateTime OccurredAtUtc,Guid? ActorId,string ActorName,string EntityType,string EntityId,Guid? BranchId,string Action,string Severity,string ChangesJson,string CorrelationId);
public sealed record AuditReviewDto(Guid Id,Guid ReviewerId,DateTime CreatedAtUtc,string Status,string Note);
public sealed record DeliveryHealth(int Pending,int Retrying,DateTime? OldestPendingAtUtc);
public sealed class AuditQuery{
 [StringLength(150)]public string? ActorName{get;set;}
 [StringLength(150)]public string? BranchName{get;set;}
 public DateTime? FromUtc{get;set;}public DateTime? ToUtc{get;set;}public Guid? ActorId{get;set;}public Guid? BranchId{get;set;}
 [StringLength(1000)]public string? EntityType{get;set;}[StringLength(40)]public string? Action{get;set;}
 [Range(1,1000000)]public int PageNumber{get;set;}=1;[Range(1,100)]public int PageSize{get;set;}=25;
}
public sealed class AddAuditReview{
 [Required,RegularExpression("^(Open|Closed)$")]public string Status{get;set;}="Open";
 [Required,StringLength(1000,MinimumLength=3)]public string Note{get;set;}="";
}
