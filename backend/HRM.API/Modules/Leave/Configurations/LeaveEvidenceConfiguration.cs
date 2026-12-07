using HRM.API.Modules.Leave.Entities;
using HRM.API.Modules.Authorization.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace HRM.API.Modules.Leave.Configurations;
public sealed class LeaveEvidenceConfiguration:IEntityTypeConfiguration<LeaveEvidence> {
 public void Configure(EntityTypeBuilder<LeaveEvidence> e) {
  e.ToTable("leave_evidences");e.HasKey(x=>x.ID);e.Property(x=>x.ID).HasColumnName("id");
  e.Property(x=>x.LeaveRequestId).HasColumnName("leave_request_id");
  e.Property(x=>x.FileName).HasColumnName("file_name").HasMaxLength(180);
  e.Property(x=>x.ContentType).HasColumnName("content_type").HasMaxLength(40);
  e.Property(x=>x.Length).HasColumnName("length");e.Property(x=>x.Content).HasColumnName("content").HasColumnType("mediumblob");
  e.Property(x=>x.Sha256).HasColumnName("sha256").HasMaxLength(64);
  e.Property(x=>x.UploadedBy).HasColumnName("uploaded_by").HasMaxLength(100);
  e.Property(x=>x.UploadedAtUtc).HasColumnName("uploaded_at_utc");
  e.Property(x=>x.LeaveStatusAtUpload).HasColumnName("leave_status_at_upload").HasMaxLength(30);
  e.HasIndex(x=>new{x.LeaveRequestId,x.Sha256}).IsUnique();
  e.HasOne<LeaveRequest>().WithMany().HasForeignKey(x=>x.LeaveRequestId).OnDelete(DeleteBehavior.Restrict);
  e.HasOne<User>().WithMany().HasForeignKey(x=>x.UploadedBy).OnDelete(DeleteBehavior.Restrict);
 }
}
