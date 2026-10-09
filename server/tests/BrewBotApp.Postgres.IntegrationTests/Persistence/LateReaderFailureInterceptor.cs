using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Postgres.IntegrationTests.Persistence;

public sealed class LateReaderFailureInterceptor(Exception failureToInject, string? targetTag = null) : DbCommandInterceptor
{
    private readonly Exception _failureToInject = failureToInject ?? throw new ArgumentNullException(nameof(failureToInject));
    private readonly string? _targetTag = targetTag;
    private int _firstRowReadCount;
    private int _injectedCount;
    private volatile bool _injectedSync;
    private volatile bool _injectedAsync;

    public int FirstRowReadCount => _firstRowReadCount;
    public int InjectedCount => _injectedCount;
    public bool InjectedSync => _injectedSync;
    public bool InjectedAsync => _injectedAsync;

    public override DbDataReader ReaderExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result)
    {
        if (Matches(command))
        {
            return new LateFailingDataReader(result, _failureToInject, this);
        }

        return base.ReaderExecuted(command, eventData, result);
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        if (Matches(command))
        {
            return ValueTask.FromResult<DbDataReader>(new LateFailingDataReader(result, _failureToInject, this));
        }

        return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
    }

    private bool Matches(DbCommand command)
    {
        if (string.IsNullOrEmpty(_targetTag))
        {
            return true;
        }

        return command.CommandText.Contains(_targetTag, StringComparison.OrdinalIgnoreCase);
    }

    internal void RecordFirstRowRead()
    {
        Interlocked.Increment(ref _firstRowReadCount);
    }

    internal void RecordInjection(bool isAsync)
    {
        Interlocked.Increment(ref _injectedCount);
        if (isAsync)
        {
            _injectedAsync = true;
        }
        else
        {
            _injectedSync = true;
        }
    }

    private sealed class LateFailingDataReader(
        DbDataReader inner,
        Exception failure,
        LateReaderFailureInterceptor interceptor) : DbDataReader
    {
        private readonly DbDataReader _inner = inner;
        private readonly Exception _failure = failure;
        private readonly LateReaderFailureInterceptor _interceptor = interceptor;
        private int _rowsRead;

        public override int Depth => _inner.Depth;
        public override int FieldCount => _inner.FieldCount;
        public override bool HasRows => _inner.HasRows;
        public override bool IsClosed => _inner.IsClosed;
        public override int RecordsAffected => _inner.RecordsAffected;
        public override object this[int ordinal] => _inner[ordinal];
        public override object this[string name] => _inner[name];

        public override void Close() => _inner.Close();
        public override bool GetBoolean(int ordinal) => _inner.GetBoolean(ordinal);
        public override byte GetByte(int ordinal) => _inner.GetByte(ordinal);
        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) =>
            _inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);
        public override char GetChar(int ordinal) => _inner.GetChar(ordinal);
        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) =>
            _inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);
        public override string GetDataTypeName(int ordinal) => _inner.GetDataTypeName(ordinal);
        public override DateTime GetDateTime(int ordinal) => _inner.GetDateTime(ordinal);
        public override decimal GetDecimal(int ordinal) => _inner.GetDecimal(ordinal);
        public override double GetDouble(int ordinal) => _inner.GetDouble(ordinal);
        public override Type GetFieldType(int ordinal) => _inner.GetFieldType(ordinal);
        public override float GetFloat(int ordinal) => _inner.GetFloat(ordinal);
        public override Guid GetGuid(int ordinal) => _inner.GetGuid(ordinal);
        public override short GetInt16(int ordinal) => _inner.GetInt16(ordinal);
        public override int GetInt32(int ordinal) => _inner.GetInt32(ordinal);
        public override long GetInt64(int ordinal) => _inner.GetInt64(ordinal);
        public override string GetName(int ordinal) => _inner.GetName(ordinal);
        public override int GetOrdinal(string name) => _inner.GetOrdinal(name);
        public override string GetString(int ordinal) => _inner.GetString(ordinal);
        public override object GetValue(int ordinal) => _inner.GetValue(ordinal);
        public override int GetValues(object[] values) => _inner.GetValues(values);
        public override bool IsDBNull(int ordinal) => _inner.IsDBNull(ordinal);
        public override bool NextResult() => _inner.NextResult();
        public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => _inner.NextResultAsync(cancellationToken);
        public override System.Collections.IEnumerator GetEnumerator() => _inner.GetEnumerator();

        public override T GetFieldValue<T>(int ordinal) => _inner.GetFieldValue<T>(ordinal);
        public override Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellationToken) =>
            _inner.GetFieldValueAsync<T>(ordinal, cancellationToken);
        public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken) =>
            _inner.IsDBNullAsync(ordinal, cancellationToken);

        public override bool Read()
        {
            if (_rowsRead == 0)
            {
                var hasRow = _inner.Read();
                if (hasRow)
                {
                    _rowsRead++;
                    _interceptor.RecordFirstRowRead();
                }

                return hasRow;
            }

            _interceptor.RecordInjection(isAsync: false);
            throw _failure;
        }

        public override async Task<bool> ReadAsync(CancellationToken cancellationToken)
        {
            if (_rowsRead == 0)
            {
                var hasRow = await _inner.ReadAsync(cancellationToken);
                if (hasRow)
                {
                    _rowsRead++;
                    _interceptor.RecordFirstRowRead();
                }

                return hasRow;
            }

            _interceptor.RecordInjection(isAsync: true);
            throw _failure;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await _inner.DisposeAsync();
            await base.DisposeAsync();
        }
    }
}
