using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HawalaExchange.Domain.Entities
{
    [Table("AuditLogs")]
    public class AuditLog : ITenantEntity
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public long TenantId { get; set; }

        public long? UserId { get; set; }

        public Guid ProcessId { get; set; }

        [Required]
        [MaxLength(50)]
        public string Action { get; set; }

        [Required]
        [MaxLength(100)]
        public string TableName { get; set; }

        [Required]
        public long RecordId { get; set; }

        [Column(TypeName = "nvarchar(max)")]
        public string? OldValue { get; set; }

        [Column(TypeName = "nvarchar(max)")]
        public string? NewValue { get; set; }

        // Storage fields are separate from the public, searchable plaintext projection.
        [System.Text.Json.Serialization.JsonIgnore]
        public string? OldValuePlain { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string? NewValuePlain { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public byte[]? OldValueCompressed { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public byte[]? NewValueCompressed { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey(nameof(UserId))]
        public virtual ApplicationUser? User { get; set; }
    }
}
