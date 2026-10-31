using FsCheck.Xunit;

// Default at least 100 generated cases per property across the whole test
// assembly (FsCheck's built-in default is 100; stated explicitly here so the
// project's ">= 100 cases per property" requirement is visible and enforced).
[assembly: Properties(MaxTest = 100)]
