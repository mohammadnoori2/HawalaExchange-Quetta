# Nonfinancial edits and audit deltas

Text-only edits to hawalas, receipts/withdrawals, expenses, currency exchanges,
transfers and capital contributions retain existing ledger rows and their IDs.
They do not rerun currency-cost valuation or detach settlement conversions.
The original ledger descriptions remain historical posting descriptions; the
edited text is available on the source document.

Hawala metadata includes sender/recipient identity and contact fields, document
image paths, external reference and notes. Only changed metadata is mirrored to
the dependent outgoing hawala; its separate reference and independently entered
unchanged recipient fields are retained. Imported row names/reference stay in sync.
Settlements, commissions, bills, execution status and closed-period snapshots are
not modified by this path. Cancelled/deleted hawalas remain noneditable.

Financial comparisons cover amounts, currencies, accounts, rates, fees, destination,
execution status and generated outgoing serial number. Any actual financial change
continues through the original validation, bill/commission protections and posting
workflow. Tenant, permission, subscription and upload-ownership checks still apply.

EF audit capture retains only changed properties for UPDATE, plus identifying
display metadata. A no-op does not produce a new audit. The extra full imported
hawala snapshot is no longer duplicated in the audit description. Real creation
and deletion of financial records still retain their necessary audit evidence.
No historical audit rows or accounting records are rewritten by deployment.

This change adds no schema migration. The separate audit-compression work has its
own migration and deployment order in `database-compression.md`.

`NonFinancialEditTests` runs against the disposable SQL fixture. Set
`HAWALA_TEST_TEMPLATE_BACKUP` to a COPY_ONLY backup to test against a copy of real
data. The fixture restores into a generated `HawalaExchangeQuettaPerformanceTests_`
database, migrates only that database and deletes only that disposable copy.
Tests compare ledger contents/IDs, unchanged settlements, SHA-256 of prior audit
rows, metadata propagation, no-op behavior and financial/tenant/cancellation guards.
