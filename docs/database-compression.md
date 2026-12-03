# Audit and SQL Server backup compression

The application uses lossless GZip for large Audit payloads and SQL Server `DECOMPRESS` for their searchable, non-persisted read projections. Existing plain rows remain readable. No accounting tables or historical log records are deleted. Direct SQL readers should use `OldValueRead`/`NewValueRead` for the complete text; `OldValue`/`NewValue` are legacy storage fields and can be null when their compressed counterpart holds the content. The application maps its existing `OldValue`/`NewValue` properties to those readable projections.

## Deployment order

1. Take and verify a full backup. Keep the previous application and database backup for rollback.
2. Apply migration `20261201180000_CompressAuditPayloads`. It only adds storage/read columns and does not rewrite old rows.
3. Deploy the new application to **all** instances. Do not run mixed old/new binaries once compressed writes begin: old binaries read only the old plaintext columns.
4. Preview history size: `./tools/Compress-AuditHistory.ps1 -DatabaseName YOUR_DATABASE`.
5. Compact history after deploying all readers: `./tools/Compress-AuditHistory.ps1 -DatabaseName YOUR_DATABASE -Apply -ConfirmDatabaseName YOUR_DATABASE`.

Compaction commits small batches, keeps all log IDs, metadata and text, and is restartable. It refuses a mismatched target and never runs automatically against production. Run it outside a financial transaction and preferably off peak. There is no automatic `SHRINK`, log deletion or accounting cleanup. The allocated MDF file may keep its previous size; freed pages can be reused by later transactions, and subsequent backups can be smaller without shrinking the live database. The migration's Down step restores plaintext before dropping compressed columns; perform application/schema rollback together.

## Backups

`DatabaseBackup:CompressSqlServerBackups` and `DatabaseBackup:RemoveRawAfterCompression` default to true. A new SQL backup is verified using `RESTORE VERIFYONLY ... WITH CHECKSUM`, compressed as standard `.bak.gz`, then expanded and hashed in memory to verify its SHA-256 and original length. A `.manifest.json` integrity receipt accompanies it. Only after a durable `.completed` receipt points to that archive may the **new raw backup** be removed. Older backup files are never swept or modified.

The web process must be able to read/write the configured `DatabaseBackup:SqlServerDirectory`; the SQL Server service must be able to create/read backups in that same server-side location. A remote SQL path must be mounted/shared appropriately. Grant access only to the backup directory and the specific service identities. If archiving is unavailable, the verified raw backup is retained and a warning is logged rather than losing the backup. `RemoveRawAfterCompression=false` retains both forms if desired.

For restoration, expand `.bak.gz` and verify its hash/length against `.manifest.json` (the `VerifiedBackupArchive.ExpandAsync` helper does this atomically), then restore the resulting `.bak` normally in SQL Server. `DatabaseBackupRunner.VerifyAsync` also accepts `.bak.gz` and verifies the expanded SQL backup. Keep the archive and its manifest together. Test an actual restore periodically; a file hash alone is not a database restore test.

## Isolated validation

Use an explicitly restored copy named `HawalaExchangeQuettaCompressionCheck_*`. Set `HAWALA_COMPRESSION_COPY_CONNECTION` and `HAWALA_COMPRESSION_CHECK_DIRECTORY` to that copy and a SQL-service-accessible test directory. Run `CompressionCopyTests` using `-p:OutputPath=obj/codex-check/bin/`. The test refuses other database names, checks every pre-existing audit record by SHA-256, hashes every non-audit business table, validates search and new compressed writes, then restores a compressed backup into another isolated database and repeats the checks.

## Local-copy validation (2026-12-02)

- Every existing Audit record, including metadata and exact readable old/new text, was compared by SHA-256 before and after migration/compaction.
- SHA-256 of all 74 non-audit business tables remained unchanged.
- Migration rollback restored readable plaintext and upgrading/compacting again preserved the same records.
- The final copied-database backup measured 286.65 MiB raw and 46.07 MiB as verified GZip; the original source snapshot was 450.52 MiB. Physical backup sizes can vary after maintenance even when logical table contents remain identical.
- A real restore into a second isolated database passed the same record/table checks and `DBCC CHECKDB` without errors.
- Production was not migrated or compacted, and the running application/IIS/Cloudflared were not stopped. Deployment and the explicit history-compaction step are still required to activate this on the original database.
