# Running the application and tests

Use Windows with the .NET 10 SDK and a reachable PostgreSQL database. Configure
`Vault__ConnectionString` in the environment (or the presentation project's
`appsettings.json`), then run:

```powershell
dotnet run --project src/PasswordManager.Presentation
```

The application connects and initializes its schema before offering setup or
unlock. Failed startup stays on the connection screen with a retry action.
Ctrl+L locks the vault. Category management is below the credential list;
category assignment is available in the selected credential's details.

Run the complete suite against a **dedicated disposable** PostgreSQL instance:

```powershell
docker run --detach --rm --name pm-tests -e POSTGRES_HOST_AUTH_METHOD=trust -e POSTGRES_DB=pm_tests -p 127.0.0.1:55438:5432 postgres:17
$env:PASSWORD_MANAGER_TEST_DATABASE = 'Host=127.0.0.1;Port=55438;Database=pm_tests;Username=postgres'
dotnet test PasswordManager.slnx
docker stop pm-tests
```

Wait for PostgreSQL to accept connections before running the tests. The local
container uses trust authentication solely for disposable tests and binds to
loopback. Never point this setting at a production vault. Milestone 8 tests
create uniquely named databases and terminate their own backend connections;
the test account needs database-creation and backend-termination privileges.
Without the environment variable, PostgreSQL tests are explicitly skipped.

The Windows presentation suite verifies buffer clearing, lock transitions,
pending-read invalidation, validation, confirmation, and keyboard isolation. Its
STA smoke test opens a temporary window, checks WPF binding errors, and writes
rendered captures using synthetic data under ignored `artifacts/ui/`.

Timing assertions measure the actual machine: startup at most 10 seconds,
setup at most 5 seconds, key derivation and category assignment at most 2
seconds each. PBKDF2 remains at or above 600,000 iterations. Test output records
the measured durations.

Password input buffers are mutable and wiped when consumed or cleared. The
credential service's existing string-based contract and WPF text rendering can
leave managed string copies until garbage collection; clearing the UI does not
claim to erase every managed-memory copy.
