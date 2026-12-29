using Servera.Core.Map;

namespace Servera.Core.Model;

/// <summary>
/// What the bar says about a service: from its project, or while that is on its way from the little the list of projects knows.
/// </summary>
/// <param name="Places">The words of its page.</param>
public sealed record ServiceBrief(Guid Id, string Name, CardMark Mark, Word Word, IReadOnlyList<ServicePlace> Places)
{
    public static ServiceBrief Of(CanvasService item) =>
        new(item.Service.Id, item.Service.Name, CardFace.Of(item).Mark, item.Condition.Word, item.Places);

    public static ServiceBrief Of(ServicePreview item) =>
        new(item.Id, item.Name, CardFace.MarkOf(item.Kind, item.Template, item.Icon, item.SourceType, item.Image), item.Word, Place.Of(item.Kind, item.SourceType == "code", standby: false));

    /// <summary>What is in view of it: a neighbour may not have the word that was open.</summary>
    public ServicePlace In(ServicePlace wanted) => Places.Contains(wanted) ? wanted : ServicePlace.Overview;

    /// <summary>In a list of names, only what is not as it should be needs words.</summary>
    public string Said => Word.Tone is Tone.Danger or Tone.Warning ? $"{Name} – {Word.Label}" : Name;
}
