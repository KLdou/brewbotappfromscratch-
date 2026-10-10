using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Postgres.IntegrationTests.Persistence;

public sealed class LateReaderFailureInterceptor(
    Exception failureToInject,
    string? targetTag = null
) : DbCommandInterceptor
{
    private readonly Exception failureToInject =
        failureToInject ?? throw new ArgumentNullException(nameof(failureToInject));
    private readonly string? targetTag = targetTag;
    private int firstRowReadCount;
    private int injectedCount;
    private volatile bool injectedSync;
    private volatile bool injectedAsync;

    public int FirstRowReadCount => this.firstRowReadCount;
    public int InjectedCount => this.injectedCount;
    public bool InjectedSync => this.injectedSync;
    public bool InjectedAsync => this.injectedAsync;

    public override DbDataReader ReaderExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result
    )
    {
        if (Matches(command))
        {
            return new LateFailingDataReader(result, this.failureToInject, this);
        }

        return base.ReaderExecuted(command, eventData, result);
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default
    )
    {
        if (Matches(command))
        {
            return ValueTask.FromResult<DbDataReader>(
                new LateFailingDataReader(result, this.failureToInject, this)
            );
        }

        return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
    }

    private bool Matches(DbCommand command)
    {
        if (string.IsNullOrEmpty(this.targetTag))
        {
            return true;
        }

        return command.CommandText.Contains(this.targetTag, StringComparison.OrdinalIgnoreCase);
    }

    internal void RecordFirstRowRead()
    {
        Interlocked.Increment(ref this.firstRowReadCount);
    }

    internal void RecordInjection(bool isAsync)
    {
        Interlocked.Increment(ref this.injectedCount);
        if (isAsync)
        {
            this.injectedAsync = true;
        }
        else
        {
            this.injectedSync = true;
        }
    }

    private sealed class LateFailingDataReader(
        DbDataReader inner,
        Exception failure,
        LateReaderFailureInterceptor interceptor
    ) : DbDataReader
    {
        private readonly DbDataReader inner = inner;
        private readonly Exception failure = failure;
        private readonly LateReaderFailureInterceptor interceptor = interceptor;
        private int rowsRead;

        public override int Depth => this.inner.Depth;
        public override int FieldCount => this.inner.FieldCount;
        public override bool HasRows => this.inner.HasRows;
        public override bool IsClosed => this.inner.IsClosed;
        public override int RecordsAffected => this.inner.RecordsAffected;
        public override object this[int ordinal] => this.inner[ordinal];
        public override object this[string name] => this.inner[name];

        public override void Close() => this.inner.Close();

        public override bool GetBoolean(int ordinal) => this.inner.GetBoolean(ordinal);

        public override byte GetByte(int ordinal) => this.inner.GetByte(ordinal);

        public override long GetBytes(
            int ordinal,
            long dataOffset,
            byte[]? buffer,
            int bufferOffset,
            int length
        ) => this.inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);

        public override char GetChar(int ordinal) => this.inner.GetChar(ordinal);

        public override long GetChars(
            int ordinal,
            long dataOffset,
            char[]? buffer,
            int bufferOffset,
            int length
        ) => this.inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);

        public override string GetDataTypeName(int ordinal) => this.inner.GetDataTypeName(ordinal);

        public override DateTime GetDateTime(int ordinal) => this.inner.GetDateTime(ordinal);

        public override decimal GetDecimal(int ordinal) => this.inner.GetDecimal(ordinal);

        public override double GetDouble(int ordinal) => this.inner.GetDouble(ordinal);

        public override Type GetFieldType(int ordinal) => this.inner.GetFieldType(ordinal);

        public override float GetFloat(int ordinal) => this.inner.GetFloat(ordinal);

        public override Guid GetGuid(int ordinal) => this.inner.GetGuid(ordinal);

        public override short GetInt16(int ordinal) => this.inner.GetInt16(ordinal);

        public override int GetInt32(int ordinal) => this.inner.GetInt32(ordinal);

        public override long GetInt64(int ordinal) => this.inner.GetInt64(ordinal);

        public override string GetName(int ordinal) => this.inner.GetName(ordinal);

        public override int GetOrdinal(string name) => this.inner.GetOrdinal(name);

        public override string GetString(int ordinal) => this.inner.GetString(ordinal);

        public override object GetValue(int ordinal) => this.inner.GetValue(ordinal);

        public override int GetValues(object[] values) => this.inner.GetValues(values);

        public override bool IsDBNull(int ordinal) => this.inner.IsDBNull(ordinal);

        public override bool NextResult() => this.inner.NextResult();

        public override Task<bool> NextResultAsync(CancellationToken cancellationToken) =>
            this.inner.NextResultAsync(cancellationToken);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.inner.GetEnumerator();

        public override T GetFieldValue<T>(int ordinal) => this.inner.GetFieldValue<T>(ordinal);

        public override Task<T> GetFieldValueAsync<T>(
            int ordinal,
            CancellationToken cancellationToken
        ) => this.inner.GetFieldValueAsync<T>(ordinal, cancellationToken);

        public override Task<bool> IsDBNullAsync(
            int ordinal,
            CancellationToken cancellationToken
        ) => this.inner.IsDBNullAsync(ordinal, cancellationToken);

        public override bool Read()
        {
            if (this.rowsRead == 0)
            {
                var hasRow = this.inner.Read();
                if (hasRow)
                {
                    this.rowsRead++;
                    this.interceptor.RecordFirstRowRead();
                }

                return hasRow;
            }

            this.interceptor.RecordInjection(isAsync: false);
            throw this.failure;
        }

        public override async Task<bool> ReadAsync(CancellationToken cancellationToken)
        {
            if (this.rowsRead == 0)
            {
                var hasRow = await this.inner.ReadAsync(cancellationToken);
                if (hasRow)
                {
                    this.rowsRead++;
                    this.interceptor.RecordFirstRowRead();
                }

                return hasRow;
            }

            this.interceptor.RecordInjection(isAsync: true);
            throw this.failure;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                this.inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await this.inner.DisposeAsync();
            await base.DisposeAsync();
        }
    }
}
