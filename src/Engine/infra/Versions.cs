using System.Security.Cryptography;
using System.Text;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Infra;

public interface ISeed
{
    int Order { get; }

    Task SeedAsync(DbSession session, CancellationToken cancellationToken);
}

public static class Receipts
{
    public static string Hash<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(EngineJson.Serialize(value))));

    public static async Task<string?> FindAsync(DbSession session, string requestId, string command, string inputHash)
    {
        var receipts = await session.QueryAsync(
            "SELECT command, input_hash, result FROM command_receipts WHERE request_id = @RequestId",
            reader => (Command: reader.Required("command"), Hash: reader.Required("input_hash"), Result: reader.Required("result")),
            new { RequestId = requestId });

        if (receipts.Count == 0)
        {
            return null;
        }

        var receipt = receipts[0];
        return receipt.Command == command && receipt.Hash == inputHash
            ? receipt.Result
            : throw new ReceiptConflictException(requestId);
    }

    public static Task SaveAsync(DbSession session, string requestId, string command, string inputHash, string resultJson, DateTimeOffset now) =>
        session.ExecuteAsync(
            "INSERT INTO command_receipts (request_id, command, input_hash, result, created_at) VALUES (@RequestId, @Command, @Hash, @Result, @Now)",
            new { RequestId = requestId, Command = command, Hash = inputHash, Result = resultJson, Now = now });

    public static async Task<VersionResult<T>> OnceAsync<T>(
    Database database,
    TimeProvider clock,
    string requestId,
    string command,
    object input,
    Func<DbSession, Task<VersionResult<T>>> write,
    CancellationToken cancellationToken)
    where T : class
    {
        if (string.IsNullOrWhiteSpace(requestId))
        {
            return VersionResult.Fail<T>(ControlErrorKind.Invalid, "A request ID is required.");
        }

        var hash = Hash(input);
        await using var session = await database.BeginAsync(cancellationToken);
        try
        {
            var earlier = await FindAsync(session, requestId, command, hash);
            if (earlier is not null)
            {
                return EngineJson.Deserialize<VersionResult<T>>(earlier)!;
            }
        }
        catch (ReceiptConflictException exception)
        {
            return VersionResult.Fail<T>(ControlErrorKind.Conflict, exception.Message);
        }

        var result = await write(session);
        if (!result.Succeeded)
        {
            return result;
        }

        await SaveAsync(session, requestId, command, hash, EngineJson.Serialize(result), clock.GetUtcNow());
        await session.CommitAsync();
        return result;
    }
}

public sealed class ReceiptConflictException(string requestId)
    : InvalidOperationException($"Request ID '{requestId}' was already used with different input.");

internal sealed class ReceiptsSchema : ISchema
{
    public string ModuleName => "infra";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS command_receipts (
            request_id TEXT PRIMARY KEY,
            command TEXT NOT NULL,
            input_hash TEXT NOT NULL,
            result TEXT NOT NULL,
            created_at TEXT NOT NULL
        );
        """;
}
