namespace LegalDesk.Migration.Tests;

/// <summary>
/// Every test that changes the shared synthetic legacy database (its rows, or a static setting of a Pre-load step) while it runs:
/// they run one at a time and never beside another test, which would otherwise read the legacy mid-change.
/// </summary>
[CollectionDefinition("Legacy writes", DisableParallelization = true)]
public sealed class LegacyWritesCollection;
