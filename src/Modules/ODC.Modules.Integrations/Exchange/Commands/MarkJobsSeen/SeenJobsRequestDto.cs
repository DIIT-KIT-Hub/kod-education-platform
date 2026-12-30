using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Integrations.Exchange.Commands.MarkJobsSeen;

/// <summary>
/// The jobs whose end the page showed.
/// </summary>
/// <param name="Ids">The jobs, those of a page of the list at most.</param>
public sealed record SeenJobsRequestDto([Required] [MaxLength(100)] [Display(Name = "Файли та імпорт")] IReadOnlyList<Guid> Ids);
