using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using PasswordManager.DataAccess.Abstractions;

namespace PasswordManager.DataAccess.Connectivity;

public sealed class ConnectionLossInterceptor(Func<IDatabaseConnector> connector) : DbCommandInterceptor
{
    private void Report(Exception error)
    {
        // An ordinary SQL error can leave the connection usable.
        if (error is NpgsqlException and not PostgresException || error is System.IO.IOException ||
            error is PostgresException postgres && (postgres.SqlState.StartsWith("08", StringComparison.Ordinal) ||
                postgres.SqlState is "57P01" or "57P02" or "57P03"))
            connector().ReportConnectionLost(error);
    }

    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData) => Report(eventData.Exception);
    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Report(eventData.Exception);
        return Task.CompletedTask;
    }
}

public sealed class ConnectionOpenFailureInterceptor(Func<IDatabaseConnector> connector) : DbConnectionInterceptor
{
    public override void ConnectionFailed(DbConnection connection, ConnectionErrorEventData eventData) =>
        connector().ReportConnectionLost(eventData.Exception);

    public override Task ConnectionFailedAsync(DbConnection connection, ConnectionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        connector().ReportConnectionLost(eventData.Exception);
        return Task.CompletedTask;
    }
}
