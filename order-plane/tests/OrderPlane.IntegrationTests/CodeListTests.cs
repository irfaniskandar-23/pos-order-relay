using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Data;
using Xunit;

namespace OrderPlane.IntegrationTests;

// ADR-0021, data model tests: each C# enum and its CHECK constraint list the same codes, so the two can't
// drift apart. The lists are read from the database as SQL Server stored them.
public partial class CodeListTests(RelayDatabase database)
{
    [Fact]
    public async Task Every_order_status_is_allowed_by_CK_Orders_Status_and_nothing_else()
    {
        Assert.Equal(Code<OrderStatus>.All.Order(), await CodesInCheckAsync("CK_Orders_Status"));
    }

    [Fact]
    public async Task Every_processing_type_is_allowed_by_CK_OutboxMessages_ProcessingType_and_nothing_else()
    {
        Assert.Equal(Code<ProcessingType>.All.Order(), await CodesInCheckAsync("CK_OutboxMessages_ProcessingType"));
    }

    [Fact]
    public async Task Every_POS_call_shape_is_described_by_CK_ProcessingResults_PosCall_and_nothing_else()
    {
        Assert.Equal(Code<PosCall>.All.Order(), await CodesInCheckAsync("CK_ProcessingResults_PosCall"));
    }

    [Fact]
    public async Task Every_result_status_allowed_by_its_CHECK_is_an_order_status()
    {
        // The five statuses a result can lead to: not RECEIVED or QUEUED.
        Assert.Subset(Code<OrderStatus>.All.ToHashSet(), (await CodesInCheckAsync("CK_ProcessingResults_ResultStatus")).ToHashSet());
    }

    private async Task<IEnumerable<string>> CodesInCheckAsync(string check)
    {
        await using RelayDbContext db = database.NewContext();
        string definition = await db.Database
            .SqlQuery<string>($"SELECT definition AS [Value] FROM sys.check_constraints WHERE name = {check}")
            .SingleAsync(TestContext.Current.CancellationToken);
        return QuotedCode().Matches(definition).Select(match => match.Groups[1].Value).Distinct().Order();
    }

    [GeneratedRegex("'([A-Z_]+)'")]
    private static partial Regex QuotedCode();
}
