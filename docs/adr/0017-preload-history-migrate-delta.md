# Pre-load closed history weeks ahead; migrate only the delta at Cutover

A Tenant's closed history (everything before its last closed accounting period) cannot change any more. It is migrated and reconciled weeks before the Cutover, while the Tenant keeps working on the Legacy Solution. On the Cutover weekend only the delta moves: open items, plus rows changed since the snapshot, found by comparing per-row hashes. Target: 4 hours or less, even for the largest firms.

We chose hash comparison over log-based change data capture (e.g. Debezium on LogMiner) because it needs no supplemental logging or other Oracle configuration changes on customers' servers, and it behaves the same on-premises, on TOTVS Cloud and on AWS/OCI.

## Consequences

- Document sequences (NFS-e/RPS numbers, boleto nosso-número, invoice numbers) must carry over exactly where the legacy left off.
- There is no rollback after go-live, only forward fixes. Before go-live, a no-go simply reopens the untouched legacy.
