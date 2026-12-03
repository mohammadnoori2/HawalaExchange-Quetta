-- Parameters: @ExpectedDatabaseName nvarchar(128), @BatchSize int.
-- Each batch commits independently; cancellation/retry preserves completed batches.
SET NOCOUNT ON;
IF @@TRANCOUNT<>0 THROW 51000, 'Audit compaction must run outside a financial transaction.', 1;
IF DB_NAME() <> @ExpectedDatabaseName THROW 51000, 'Unexpected database; audit compaction refused.', 1;
IF @BatchSize NOT BETWEEN 1 AND 500 THROW 51000, 'Invalid audit batch size.', 1;
IF COL_LENGTH('dbo.AuditLogs','OldValueCompressed') IS NULL THROW 51000, 'Audit compression migration is required.', 1;
DECLARE @Total bigint=0, @Changed int=1;
WHILE @Changed>0
BEGIN
    ;WITH batch AS (
        SELECT TOP(@BatchSize) Id FROM dbo.AuditLogs WITH (UPDLOCK,ROWLOCK)
        WHERE (DATALENGTH(OldValue)>=1024 AND DATALENGTH(COMPRESS(OldValue))<DATALENGTH(OldValue))
           OR (DATALENGTH(NewValue)>=1024 AND DATALENGTH(COMPRESS(NewValue))<DATALENGTH(NewValue))
        ORDER BY Id
    )
    UPDATE a SET
        OldValueCompressed=CASE WHEN DATALENGTH(a.OldValue)>=1024 AND DATALENGTH(p.OldPacked)<DATALENGTH(a.OldValue) THEN p.OldPacked WHEN a.OldValue IS NOT NULL THEN NULL ELSE a.OldValueCompressed END,
        NewValueCompressed=CASE WHEN DATALENGTH(a.NewValue)>=1024 AND DATALENGTH(p.NewPacked)<DATALENGTH(a.NewValue) THEN p.NewPacked WHEN a.NewValue IS NOT NULL THEN NULL ELSE a.NewValueCompressed END,
        OldValue=CASE WHEN DATALENGTH(a.OldValue)>=1024 AND DATALENGTH(p.OldPacked)<DATALENGTH(a.OldValue) THEN NULL ELSE a.OldValue END,
        NewValue=CASE WHEN DATALENGTH(a.NewValue)>=1024 AND DATALENGTH(p.NewPacked)<DATALENGTH(a.NewValue) THEN NULL ELSE a.NewValue END
    FROM dbo.AuditLogs a JOIN batch b ON b.Id=a.Id
    CROSS APPLY (SELECT COMPRESS(a.OldValue) AS OldPacked,COMPRESS(a.NewValue) AS NewPacked) p;
    SET @Changed=@@ROWCOUNT;
    SET @Total+=@Changed;
END;
SELECT @Total;
