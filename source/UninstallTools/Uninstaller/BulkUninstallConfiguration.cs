namespace UninstallTools.Uninstaller;

public sealed record BulkUninstallConfiguration(bool PreferQuiet, bool Simulate, bool RetryFailedQuiet);
