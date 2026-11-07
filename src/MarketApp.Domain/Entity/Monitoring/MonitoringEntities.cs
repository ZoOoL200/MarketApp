namespace MarketApp.Domain.Entity.Monitoring;
public sealed class AuditEvent
{
 public Guid Id {get;set;}=Guid.NewGuid();
 public DateTime OccurredAtUtc {get;set;}=DateTime.UtcNow;
 public Guid? ActorId {get;set;}
 public string ActorName {get;set;}="System";
 public string CorrelationId {get;set;}="";
 public string EntityType {get;set;}="";
 public string EntityId {get;set;}="";
 public Guid? BranchId {get;set;}
 public string Action {get;set;}="";
 public string Severity {get;set;}="Information";
 public string ChangesJson {get;set;}="{}";
}
public sealed class NotificationOutbox
{
 public Guid Id {get;set;}=Guid.NewGuid();
 public Guid AuditEventId {get;set;}
 public DateTime CreatedAtUtc {get;set;}=DateTime.UtcNow;
 public DateTime NextAttemptAtUtc {get;set;}=DateTime.UtcNow;
 public DateTime? CompletedAtUtc {get;set;}
 public int Attempts {get;set;}
 public string? LastErrorCode {get;set;}
}
public sealed class UserNotification
{
 public Guid Id {get;set;}=Guid.NewGuid();
 public Guid UserId {get;set;}
 public Guid AuditEventId {get;set;}
 public string Title {get;set;}="";
 public string Severity {get;set;}="Information";
 public string Link {get;set;}="/notifications";
 public DateTime CreatedAtUtc {get;set;}=DateTime.UtcNow;
 public DateTime? ReadAtUtc {get;set;}
 public DateTime? AcknowledgedAtUtc {get;set;}
 public DateTime? ArchivedAtUtc {get;set;}
}
public sealed class AuditReview
{
 public Guid Id {get;set;}=Guid.NewGuid();
 public Guid AuditEventId {get;set;}
 public Guid ReviewerId {get;set;}
 public DateTime CreatedAtUtc {get;set;}=DateTime.UtcNow;
 public string Status {get;set;}="Open";
 public string Note {get;set;}="";
}
