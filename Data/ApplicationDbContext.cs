using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using GroupBudget.Models;

namespace GroupBudget.Data;

public class ApplicationDbContext : IdentityDbContext, IDataProtectionKeyContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<BudgetBatch> BudgetBatches => Set<BudgetBatch>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<BaselineRecord> BaselineRecords => Set<BaselineRecord>();
    public DbSet<BaselineSnapshot> BaselineSnapshots => Set<BaselineSnapshot>();
    public DbSet<ActualDetail> ActualDetails => Set<ActualDetail>();
    public DbSet<SubjectDepartmentScope> SubjectDepartmentScopes => Set<SubjectDepartmentScope>();
    public DbSet<SubjectMapping> SubjectMappings => Set<SubjectMapping>();
    public DbSet<BudgetImportBatch> BudgetImportBatches => Set<BudgetImportBatch>();
    public DbSet<FilingForm> FilingForms => Set<FilingForm>();
    public DbSet<ReportLine> ReportLines => Set<ReportLine>();
    public DbSet<ReviewRecord> ReviewRecords => Set<ReviewRecord>();
    public DbSet<FormVersion> FormVersions => Set<FormVersion>();
    public DbSet<OperationLog> OperationLogs => Set<OperationLog>();
    public DbSet<UserOrganization> UserOrganizations => Set<UserOrganization>();

    // 资金报表：四级组织、流水、导入批次与账号绑定（与预算填报数据互不干扰）
    public DbSet<FundUnit> FundUnits => Set<FundUnit>();
    public DbSet<FundFlow> FundFlows => Set<FundFlow>();
    public DbSet<FundImportBatch> FundImportBatches => Set<FundImportBatch>();
    public DbSet<FundAccountBinding> FundAccountBindings => Set<FundAccountBinding>();

    // 日报填报：每日底稿明细、校验问题与上交留痕
    public DbSet<DailyReport> DailyReports => Set<DailyReport>();
    public DbSet<DailyReportRow> DailyReportRows => Set<DailyReportRow>();
    public DbSet<DailyReportCheck> DailyReportChecks => Set<DailyReportCheck>();
    public DbSet<DailyReportSubmission> DailyReportSubmissions => Set<DailyReportSubmission>();
    public DbSet<WeChatBinding> WeChatBindings => Set<WeChatBinding>();

    /// <summary>Data Protection 密钥环：存库后多实例/重启仍能解开登录 Cookie 与防伪令牌。</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // 同一部门同一批次只能有一张有效单据（数据库层兜底）
        builder.Entity<FilingForm>()
            .HasIndex(x => new { x.BudgetBatchId, x.OrganizationId })
            .IsUnique();

        builder.Entity<ReportLine>()
            .HasIndex(x => new { x.FilingFormId, x.SubjectId, x.ExpenseType })
            .IsUnique();
        // 为既有填报明细迁移回填默认费用属性，且新建行在数据库层也有默认值。
        builder.Entity<ReportLine>().Property(x => x.ExpenseType).HasDefaultValue("基本支出");

        builder.Entity<BaselineRecord>().Property(x => x.BudgetBaselineProject).HasDefaultValue(0m);
        builder.Entity<BaselineRecord>().Property(x => x.ActualBaselineProject).HasDefaultValue(0m);
        builder.Entity<BaselineSnapshot>().Property(x => x.BudgetBaselineProject).HasDefaultValue(0m);
        builder.Entity<BaselineSnapshot>().Property(x => x.ActualBaselineProject).HasDefaultValue(0m);

        builder.Entity<SubjectMapping>().HasIndex(x => x.AccountingSubjectName).IsUnique();
        builder.Entity<SubjectDepartmentScope>()
            .HasIndex(x => new { x.SubjectId, x.OrganizationId })
            .IsUnique();
        builder.Entity<ActualDetail>()
            .HasIndex(x => new { x.BudgetBatchId, x.OrganizationId, x.AccountingPeriod });
        builder.Entity<ActualDetail>()
            .HasIndex(x => new { x.BudgetBatchId, x.SubjectId, x.OrganizationId });
        builder.Entity<BudgetImportBatch>().HasIndex(x => x.ImportedAt);

        builder.Entity<BaselineRecord>()
            .HasIndex(x => new { x.BudgetBatchId, x.OrganizationId, x.SubjectId, x.Version })
            .IsUnique();

        builder.Entity<BaselineSnapshot>()
            .HasIndex(x => new { x.BudgetBatchId, x.Version, x.OrganizationId, x.SubjectId })
            .IsUnique();

        builder.Entity<Subject>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<UserOrganization>().HasIndex(x => x.UserId).IsUnique();

        builder.Entity<FundUnit>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<FundUnit>().HasIndex(x => new { x.ParentId, x.SortOrder });
        builder.Entity<FundFlow>()
            .HasIndex(x => new { x.FundUnitId, x.OccurredAt, x.FiscalYear, x.FiscalMonth });
        builder.Entity<FundFlow>().HasIndex(x => x.FundImportBatchId);
        builder.Entity<FundAccountBinding>().HasIndex(x => x.UserId).IsUnique();
        builder.Entity<FundFlow>().HasOne(x => x.FundUnit).WithMany()
            .HasForeignKey(x => x.FundUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<FundFlow>().HasOne(x => x.ImportBatch).WithMany(x => x.Flows)
            .HasForeignKey(x => x.FundImportBatchId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<FundAccountBinding>().HasOne(x => x.FundUnit).WithMany()
            .HasForeignKey(x => x.FundUnitId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<DailyReport>().HasIndex(x => x.ReportDate).IsUnique();
        builder.Entity<DailyReportRow>()
            .HasIndex(x => new { x.DailyReportId, x.FundUnitId });
        builder.Entity<DailyReportRow>()
            .HasIndex(x => new { x.DailyReportId, x.SourceRowNumber });
        builder.Entity<DailyReportCheck>()
            .HasIndex(x => new { x.DailyReportId, x.IsResolved });
        builder.Entity<DailyReportSubmission>().HasIndex(x => x.DailyReportId);
        builder.Entity<WeChatBinding>().HasIndex(x => x.OpenId).IsUnique();
        builder.Entity<WeChatBinding>().HasIndex(x => x.UserId).IsUnique();
        builder.Entity<DailyReportRow>().HasOne(x => x.Report).WithMany(x => x.Rows)
            .HasForeignKey(x => x.DailyReportId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<DailyReportRow>().HasOne(x => x.FundUnit).WithMany()
            .HasForeignKey(x => x.FundUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DailyReportCheck>().HasOne(x => x.Row).WithMany()
            .HasForeignKey(x => x.DailyReportRowId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<DailyReportSubmission>().HasOne<DailyReport>().WithMany(x => x.Submissions)
            .HasForeignKey(x => x.DailyReportId).OnDelete(DeleteBehavior.Cascade);

        // 避免多重级联路径，历史数据只增不删
        builder.Entity<BaselineRecord>().HasOne(x => x.Subject).WithMany()
            .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<BaselineSnapshot>().HasOne(x => x.Subject).WithMany()
            .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<ReportLine>().HasOne(x => x.Subject).WithMany(x => x.ReportLines)
            .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SubjectMapping>().HasOne(x => x.Subject).WithMany(x => x.Mappings)
            .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SubjectDepartmentScope>().HasOne(x => x.Subject).WithMany(x => x.DepartmentScopes)
            .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SubjectDepartmentScope>().HasOne(x => x.Organization).WithMany(x => x.SubjectDepartmentScopes)
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<ActualDetail>().HasOne(x => x.BudgetImportBatch).WithMany(x => x.ActualDetails)
            .HasForeignKey(x => x.BudgetImportBatchId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<ActualDetail>().HasOne(x => x.BudgetBatch).WithMany(x => x.ActualDetails)
            .HasForeignKey(x => x.BudgetBatchId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<ActualDetail>().HasOne(x => x.Organization).WithMany(x => x.ActualDetails)
            .HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<ActualDetail>().HasOne(x => x.Subject).WithMany()
            .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }
}
