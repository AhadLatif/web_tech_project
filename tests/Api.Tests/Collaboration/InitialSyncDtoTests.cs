using System.Text.Json;
using Api.Features.Collaboration;
using Xunit;

namespace Api.Tests.Collaboration;

public class InitialSyncDtoTests
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    [Fact]
    public void NewDocument_HasEmptyInitialState()
    {
        var dto = new InitialSyncDto(
            Snapshot: null,
            Updates: Array.Empty<byte[]>(),
            LatestSeq: 0,
            EffectiveRole: "Owner",
            DisplayName: "Muhammad Ahmed"
        );

        Assert.Null(dto.Snapshot);
        Assert.Empty(dto.Updates);
        Assert.Equal(0L, dto.LatestSeq);
        Assert.Equal("Owner", dto.EffectiveRole);
        Assert.Equal("Muhammad Ahmed", dto.DisplayName);
    }

    [Fact]
    public void ExistingDocument_PreservesSnapshotAndUpdates()
    {
        byte[] snapshot = { 1, 2, 3 };

        byte[][] updates =
        {
            new byte[] { 4, 5, 6 },
            new byte[] { 7, 8, 9 }
        };

        var dto = new InitialSyncDto(
            Snapshot: snapshot,
            Updates: updates,
            LatestSeq: 2,
            EffectiveRole: "Editor",
            DisplayName: "Ahmed"
        );

        Assert.Equal(snapshot, dto.Snapshot);
        Assert.Equal(2, dto.Updates.Length);
        Assert.Equal(updates[0], dto.Updates[0]);
        Assert.Equal(updates[1], dto.Updates[1]);
        Assert.Equal(2L, dto.LatestSeq);
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData("Editor")]
    [InlineData("Viewer")]
    public void Serialization_PreservesUserRole(string role)
    {
        var dto = new InitialSyncDto(
            Snapshot: null,
            Updates: Array.Empty<byte[]>(),
            LatestSeq: 0,
            EffectiveRole: role,
            DisplayName: "Ahmed"
        );

        var json = JsonSerializer.Serialize(dto, JsonOptions);

        using var document = JsonDocument.Parse(json);

        Assert.Equal(
            role,
            document.RootElement.GetProperty("effectiveRole").GetString()
        );
    }

    [Fact]
    public void Serialization_MatchesFrontendContract()
    {
        var dto = new InitialSyncDto(
            Snapshot: new byte[] { 1, 2, 3 },
            Updates: new byte[][]
            {
                new byte[] { 4, 5, 6 }
            },
            LatestSeq: 1,
            EffectiveRole: "Editor",
            DisplayName: "Ahmed"
        );

        var json = JsonSerializer.Serialize(dto, JsonOptions);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(
            "AQID",
            root.GetProperty("snapshot").GetString()
        );

        Assert.Equal(
            "BAUG",
            root.GetProperty("updates")[0].GetString()
        );

        Assert.Equal(
            1L,
            root.GetProperty("latestSeq").GetInt64()
        );

        Assert.Equal(
            "Editor",
            root.GetProperty("effectiveRole").GetString()
        );

        Assert.Equal(
            "Ahmed",
            root.GetProperty("displayName").GetString()
        );
    }

    [Fact]
    public void Serialization_HandlesMissingSnapshot()
    {
        var dto = new InitialSyncDto(
            Snapshot: null,
            Updates: Array.Empty<byte[]>(),
            LatestSeq: 0,
            EffectiveRole: "Viewer",
            DisplayName: "Guest"
        );

        var json = JsonSerializer.Serialize(dto, JsonOptions);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(
            JsonValueKind.Null,
            root.GetProperty("snapshot").ValueKind
        );

        Assert.Equal(
            0,
            root.GetProperty("updates").GetArrayLength()
        );
    }
}
