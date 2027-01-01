#nullable enable
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class InboxNotification
{
    public Guid TenantId {get;set;}
    public Guid Id {get;set;}
    public long RecipientId {get;set;}
    public long SenderId {get;set;}
    public string Title {get;set;}="";
    public string Body {get;set;}="";
    public DateTimeOffset CreatedUtc {get;set;}
    public DateTimeOffset? ReadUtc {get;set;}
}
public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options):DbContext(options)
{
    public DbSet<InboxNotification> Inbox=>Set<InboxNotification>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InboxNotification>(e=>{
            e.ToTable("InboxNotification");e.HasKey(x=>new{x.TenantId,x.Id});
            e.Property(x=>x.Title).HasMaxLength(200);e.Property(x=>x.Body).HasMaxLength(2000);
            e.HasIndex(x=>new{x.TenantId,x.RecipientId,x.CreatedUtc,x.Id});
        });
    }
}
