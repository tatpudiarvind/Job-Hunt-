using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;

namespace ArvindJobHunter.Application.Tests;

/// <summary>An answer of an AI provider is read as the shape the caller asked for, or refused with the reason; nothing is filled in.</summary>
public sealed class LlmAnswerTests
{
    private sealed record Shape(List<string> Items, string? Note = null, int? Count = null);

    private sealed record Outer(List<Shape?> Shapes);

    [Theory]
    [InlineData("""Here it is: {"items":["a"],"note":"n"} Hope this helps.""")]
    [InlineData("""{"ITEMS":["a"],"somethingElse":true}""")]
    [InlineData("""{"items":["a"],"count":"3"}""")]
    public void AnAnswerOfTheShapeAskedFor_IsRead_WithTextAroundIt_InAnyCase_AndWithANumberWrittenAsText(string content) =>
        Assert.Equal(["a"], LlmAnswer.Read<Shape>(content).Items);

    [Theory]
    [InlineData("""{"note":"n"}""", "it has no items.")]
    [InlineData("""{"items":null}""", "its items is null.")]
    [InlineData("""{"items":"a"}""", "its items is not of the kind asked for.")]
    [InlineData("""{"items":["a"],"count":"many"}""", "its count is not of the kind asked for.")]
    [InlineData("""{"items": ["a"}""", "it is not valid JSON.")]
    [InlineData("I cannot help with that.", "it held no JSON object.")]
    [InlineData("  ", "it was empty.")]
    public void AnAnswerOfAnotherShape_IsRefused_WithTheReason_AndThePromptItAnswered(string content, string reason)
    {
        var error = Assert.Throws<LlmAnswerException>(() => LlmAnswer.Read<Shape>(content, PromptCatalog.JobAnalysis));

        Assert.Equal(reason, error.Reason);
        Assert.Equal(PromptCatalog.JobAnalysis, error.Prompt);
        Assert.Equal($"The AI provider's answer could not be used: {reason}", error.Message);
        Assert.IsAssignableFrom<InvalidOperationException>(error);
    }

    [Fact]
    public void AnElementOfAList_MayBeNull_ButAPartAnElementRequires_IsRequiredAsWell()
    {
        Assert.Equal(2, LlmAnswer.Read<Outer>("""{"shapes":[null,{"items":[]}]}""").Shapes.Count);
        Assert.Equal("it has no items.", Assert.Throws<LlmAnswerException>(() => LlmAnswer.Read<Outer>("""{"shapes":[{"note":"n"}]}""")).Reason);
    }

    [Fact]
    public async Task AskAsync_TellsTheProviderTheShape_AndReadsTheAnswer()
    {
        var provider = new RecordingProvider("""{"items":["a","b"]}""");

        var (value, response) = await provider.AskAsync<Shape>(new LlmRequest("system", [], "Shape", Prompt: PromptCatalog.ResumeChanges), CancellationToken.None);

        Assert.Equal(["a", "b"], value.Items);
        Assert.Equal("Recording", response.Provider);
        Assert.Equal((typeof(Shape), PromptCatalog.ResumeChanges), (provider.Asked!.Answer, provider.Asked.Prompt));
    }

    private sealed class RecordingProvider(string content) : ILlmProvider
    {
        public LlmRequest? Asked { get; private set; }
        public string Name => "Recording";
        public bool IsConfigured => true;

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
        {
            Asked = request;
            return Task.FromResult(new LlmResponse(content, Name, "model"));
        }
    }
}
