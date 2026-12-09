using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Functions.Processing;
using Xunit;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// The processor reads the message's identifiers and why it was sent (ADR-0003 §4, M1.12b design).
/// </summary>
public sealed class ProcessorFunctionReadTests
{
    [Fact]
    public void An_edit_message_is_read_with_its_type()
    {
        var body = BinaryData.FromString("""{"platform":"grab","platformOrderId":"123-CYNKLPCVRN5","platformShortOrderNumber":"GF-123","processingType":"EDIT"}""");

        ProcessingRequest? request = ProcessorFunction.Read(body);

        Assert.Equal(new ProcessingRequest("grab", "123-CYNKLPCVRN5", "GF-123", ProcessingType.Edit), request);
    }

    [Fact]
    public void A_message_without_a_type_is_unreadable()
    {
        var body = BinaryData.FromString("""{"platform":"grab","platformOrderId":"123-CYNKLPCVRN5","platformShortOrderNumber":"GF-123"}""");

        ProcessingRequest? request = ProcessorFunction.Read(body);

        Assert.Null(request);
    }

    [Fact]
    public void A_message_with_an_unknown_type_is_unreadable()
    {
        var body = BinaryData.FromString("""{"platform":"grab","platformOrderId":"123-CYNKLPCVRN5","platformShortOrderNumber":"GF-123","processingType":"LATER"}""");

        ProcessingRequest? request = ProcessorFunction.Read(body);

        Assert.Null(request);
    }
}
