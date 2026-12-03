using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using HawalaExchange.Application.Interfaces;
using HawalaExchange.Domain.Entities;
using HawalaExchange.Infrastructure.Data;
using HawalaExchange.Web.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace HawalaExchange.NavigationTests;

public sealed class CompressionCopyFactAttribute : FactAttribute
{
    public CompressionCopyFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HAWALA_COMPRESSION_COPY_CONNECTION")))
            Skip = "Explicit isolated database copy is required.";
    }
}

public sealed class CompressionCopyTests(ITestOutputHelper output)
{
    [CompressionCopyFact]
    public async Task Copy_preserves_every_audit_and_financial_table_and_restores_a_compressed_backup()
    {
        var connectionString = Environment.GetEnvironmentVariable("HAWALA_COMPRESSION_COPY_CONNECTION")!;
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (!System.Text.RegularExpressions.Regex.IsMatch(builder.InitialCatalog,"^HawalaExchangeQuettaCompressionCheck_[A-Za-z0-9_]+$"))
            throw new InvalidOperationException("Only the explicitly named compression test copy may be modified.");
        var folder = Environment.GetEnvironmentVariable("HAWALA_COMPRESSION_CHECK_DIRECTORY")!;
        Assert.True(Directory.Exists(folder));
        await using var connection = new SqlConnection(connectionString); await connection.OpenAsync();
        var beforeFinancial = await FinancialHashes(connection);
        var beforeAudit = await AuditHashes(connection);
        var tenantId = Convert.ToInt64(await Scalar(connection, "SELECT TOP(1) TenantId FROM dbo.AuditLogs ORDER BY Id"));
        var tenant = new Mock<ICurrentTenant>(); tenant.SetupGet(x => x.TenantId).Returns(tenantId);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString, x => x.CommandTimeout(600)).Options;
        await using var context = new ApplicationDbContext(options, tenant.Object);
        Assert.False(context.Database.HasPendingModelChanges(), "Migration snapshot must match the application model.");
        await context.Database.MigrateAsync();
        Assert.Equal(beforeAudit, await AuditHashes(connection));
        var compacted = await AuditPayloadMaintenance.CompactAsync(context, builder.InitialCatalog);
        Assert.Equal(beforeAudit, await AuditHashes(connection));
        Assert.Equal(0, await AuditPayloadMaintenance.CompactAsync(context, builder.InitialCatalog));
        Assert.Equal(beforeFinancial, await FinancialHashes(connection));

        var text = string.Concat(Enumerable.Repeat("{\"مشتری\":\"آزمایش کابل 😀\",\"مبلغ\":125000}\n", 1000));
        var audit = new AuditLog { TenantId=tenantId, ProcessId=Guid.NewGuid(), Action="COMPRESSION_CHECK", TableName="Hawalas", RecordId=1, OldValue=text, NewValue=text+" updated" };
        context.AuditLogs.Add(audit); await context.SaveChangesAsync();
        Assert.Null(audit.OldValuePlain); Assert.NotNull(audit.OldValueCompressed);
        context.ChangeTracker.Clear();
        var loaded = await context.AuditLogs.IgnoreQueryFilters().SingleAsync(x=>x.Id==audit.Id);
        Assert.Equal(text, loaded.OldValue); Assert.Equal(text+" updated", loaded.NewValue);
        Assert.True(await context.AuditLogs.IgnoreQueryFilters().AnyAsync(x=>x.Id==audit.Id && x.NewValue!.Contains("آزمایش کابل")));
        loaded.OldValue = text + " second"; loaded.NewValue = "small value";
        await context.SaveChangesAsync(); context.ChangeTracker.Clear();
        loaded = await context.AuditLogs.IgnoreQueryFilters().SingleAsync(x=>x.Id==audit.Id);
        Assert.Equal(text+" second",loaded.OldValue); Assert.Equal("small value",loaded.NewValue);
        Assert.Null(loaded.NewValueCompressed); Assert.Equal("small value",loaded.NewValuePlain);
        // Also exercise the synchronous SaveChanges path used by some financial services.
        loaded.NewValue=text+" synchronous"; context.SaveChanges(); context.ChangeTracker.Clear();
        Assert.Equal(text+" synchronous",(await context.AuditLogs.IgnoreQueryFilters().SingleAsync(x=>x.Id==audit.Id)).NewValue);
        Assert.Equal(beforeFinancial, await FinancialHashes(connection));
        var finalAudit = await AuditHashes(connection);
        foreach(var original in beforeAudit) Assert.Equal(original.Value, finalAudit[original.Key]);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["Database:Provider"]="SqlServer", ["ConnectionStrings:DefaultConnection"]=connectionString }).Build();
        var backupOptions = Options.Create(new DatabaseBackupOptions { Directory=folder, SqlServerDirectory=folder });
        var runner = new DatabaseBackupRunner(configuration, backupOptions);
        var raw = await runner.CreateAsync("compression-check-"+Guid.NewGuid().ToString("N")[..8],default);
        await runner.VerifyAsync(raw,default);
        var rawBytes = new FileInfo(raw).Length;
        var archive = await new DatabaseBackupArchiver(backupOptions).ArchiveAsync(raw,default);
        Assert.EndsWith(".bak.gz",archive);
        await runner.VerifyAsync(archive,default);
        var expanded = Path.Combine(folder,"verified-restore.bak");
        await VerifiedBackupArchive.ExpandAsync(archive,expanded,default);
        var restoreName=builder.InitialCatalog+"_Restored_"+Guid.NewGuid().ToString("N")[..6];
        await Restore(connectionString,expanded,restoreName);
        var restoredBuilder=new SqlConnectionStringBuilder(connectionString){InitialCatalog=restoreName};
        await using(var restored=new SqlConnection(restoredBuilder.ConnectionString))
        {
            await restored.OpenAsync();
            Assert.Equal(finalAudit,await AuditHashes(restored));
            Assert.Equal(beforeFinancial,await FinancialHashes(restored));
        }
        new DatabaseBackupArchiver(backupOptions).RemoveVerifiedRaw(raw,archive);
        Assert.False(File.Exists(raw));
        // This is a known test-owned extraction, not a historical backup.
        File.Delete(expanded);
        output.WriteLine($"Copy: {builder.InitialCatalog}; restored copy: {restoreName}; original logs: {beforeAudit.Count}; compacted: {compacted}; backup: {rawBytes/1048576.0:F2} MiB -> {new FileInfo(archive).Length/1048576.0:F2} MiB; financial tables verified: {beforeFinancial.Count}.");
        output.WriteLine($"Verified archive: {archive}");
    }

    [CompressionCopyFact]
    public async Task Migration_rollback_restores_plaintext_without_changing_any_history()
    {
        var connectionString=Environment.GetEnvironmentVariable("HAWALA_COMPRESSION_COPY_CONNECTION")!;
        var builder=new SqlConnectionStringBuilder(connectionString);
        if(!System.Text.RegularExpressions.Regex.IsMatch(builder.InitialCatalog,"^HawalaExchangeQuettaCompressionCheck_[A-Za-z0-9_]+$"))throw new InvalidOperationException("Unsafe copy target.");
        await using var connection=new SqlConnection(connectionString);await connection.OpenAsync();
        var audits=await AuditHashes(connection);var tables=await FinancialHashes(connection);
        var options=new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString,x=>x.CommandTimeout(600)).Options;
        await using var context=new ApplicationDbContext(options,Mock.Of<ICurrentTenant>());
        var migrator=context.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
        await migrator.MigrateAsync("20261110180000_CashExecutedHawalas");
        Assert.Equal(audits,await AuditHashes(connection));
        Assert.Equal(tables,await FinancialHashes(connection));
        await context.Database.MigrateAsync();
        await AuditPayloadMaintenance.CompactAsync(context,builder.InitialCatalog);
        Assert.Equal(audits,await AuditHashes(connection));
        Assert.Equal(tables,await FinancialHashes(connection));
        output.WriteLine($"Migration rollback/upgrade preserved {audits.Count} audit records and {tables.Count} other tables.");
    }

    private static async Task<object?> Scalar(SqlConnection connection,string sql)
    { await using var command=new SqlCommand(sql,connection){CommandTimeout=600};return await command.ExecuteScalarAsync(); }

    private static async Task<SortedDictionary<long,string>> AuditHashes(SqlConnection connection)
    {
        var projected=Convert.ToInt32(await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.AuditLogs') AND name='OldValueRead'"))>0;
        var old=projected?"OldValueRead":"OldValue";var fresh=projected?"NewValueRead":"NewValue";
        await using var command=new SqlCommand($"SELECT Id,TenantId,UserId,ProcessId,Action,TableName,RecordId,CreatedAt,TransactionId,{old},{fresh} FROM dbo.AuditLogs ORDER BY Id",connection){CommandTimeout=600};
        await using var reader=await command.ExecuteReaderAsync();var result=new SortedDictionary<long,string>();
        while(await reader.ReadAsync())
        {
            var values=new object?[reader.FieldCount];for(var i=0;i<values.Length;i++)values[i]=reader.IsDBNull(i)?null:reader.GetValue(i);
            result.Add(reader.GetInt64(0),Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(values))));
        }
        return result;
    }
    private static async Task<SortedDictionary<string,string>> FinancialHashes(SqlConnection connection)
    {
        var tables=new List<(string Table,string Order)>();
        const string sql="SELECT QUOTENAME(s.name)+'.'+QUOTENAME(t.name),COALESCE((SELECT STRING_AGG(QUOTENAME(c.name),',') WITHIN GROUP(ORDER BY ic.key_ordinal) FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=t.object_id AND i.is_primary_key=1),'(SELECT 0)') FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE t.is_ms_shipped=0 AND t.name NOT IN('AuditLogs','__EFMigrationsHistory') ORDER BY s.name,t.name";
        await using(var command=new SqlCommand(sql,connection))
        await using(var reader=await command.ExecuteReaderAsync())while(await reader.ReadAsync())tables.Add((reader.GetString(0),reader.GetString(1)));
        var result=new SortedDictionary<string,string>();
        foreach(var table in tables)
        {
            var hashValue=(await Scalar(connection,$"SELECT HASHBYTES('SHA2_256',CONVERT(varbinary(max),COALESCE((SELECT * FROM {table.Table} ORDER BY {table.Order} FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')))"))!;
            Assert.True(hashValue is byte[],"Missing SHA-256 for "+table.Table);
            result.Add(table.Table,Convert.ToHexString((byte[])hashValue));
        }
        return result;
    }
    private static async Task Restore(string connectionString,string file,string database)
    {
        if(!System.Text.RegularExpressions.Regex.IsMatch(database,"^HawalaExchangeQuettaCompressionCheck_[A-Za-z0-9_]+$"))throw new InvalidOperationException("Unsafe restore target.");
        var master=new SqlConnectionStringBuilder(connectionString){InitialCatalog="master"};
        await using var connection=new SqlConnection(master.ConnectionString);await connection.OpenAsync();
        await using var command=new SqlCommand("IF DB_ID(@database) IS NOT NULL THROW 51000,'Refusing to overwrite restore target',1; DECLARE @dir nvarchar(4000)=CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultDataPath')); DECLARE @data nvarchar(4000)=@dir+@database+'.mdf',@log nvarchar(4000)=@dir+@database+'_log.ldf'; RESTORE DATABASE @database FROM DISK=@file WITH MOVE N'HawalaExchangeQuettaDb' TO @data,MOVE N'HawalaExchangeQuettaDb_log' TO @log,RECOVERY;",connection){CommandTimeout=600};
        command.Parameters.AddWithValue("@database",database);command.Parameters.AddWithValue("@file",file);await command.ExecuteNonQueryAsync();
    }
}
