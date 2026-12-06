using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Data;
using Xunit;

namespace OrderPlane.IntegrationTests;

// ADR-0021, data model tests: the payload is stored untouched. SQL's hash of the stored payload equals the
// hash of the bytes sent, even with Chinese characters and an emoji. A varchar parameter would have turned
// them into "?" with no error (data-model.md, DBA notes). The webhook's half of this rule, never parsing the
// body before the save, is tested with the webhook.
public class RawPayloadTests(RelayDatabase database)
{
    [Fact]
    public async Task A_payload_with_Chinese_characters_is_stored_byte_for_byte()
    {
        const string Payload = """{"orderID":"123-CYNKLPCVRN5","merchantName":"新口味茶餐室","items":[{"name":"奶茶 🍵","quantity":2}]}""";
        Order order = await TestRows.SaveOrderWithVersionAsync(database);

        await using (RelayDbContext db = database.NewContext())
        {
            OrderVersion edit = TestRows.NewVersion(order.Id, Payload);
            edit.Version = 2;
            edit.IsEdit = true;
            db.OrderVersions.Add(edit);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using RelayDbContext reader = database.NewContext();
        OrderVersion stored = await reader.OrderVersions.SingleAsync(
            version => version.OrderId == order.Id && version.Version == 2, TestContext.Current.CancellationToken);
        Assert.Equal(Payload, stored.RawPayload);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(Payload)), stored.PayloadHash);
    }
}
