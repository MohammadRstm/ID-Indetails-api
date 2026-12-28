using System.ComponentModel;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;
using ID_Indetails.api.Services.Execution.Abstraction;

namespace ID_Indetails.api.Proton.Actions;

/// <param name="Before">The types as proposed (<see cref="WorkTypeText.Signature"/>): if any changed since, the change is refused.</param>
public sealed record WorkTypeArgs(ProtonLabelStep Step, long? Id, string Before, WorkTypeRequest? Name, WorkTypeOrderRequest? Order);

public sealed record WorkTypeInput : ProtonActionInput
{
    [Description("create, rename, archive (it can no longer be picked; sites that have it keep it), restore, order (the pick list), or delete (only a type no site ever had).")]
    public required ProtonLabelStep Step { get; init; }

    [Description("create: the new type's name. rename, archive, restore, delete: the existing type, by name.")]
    public string? Name { get; init; }

    [Description("rename: the new name.")]
    public string? NewName { get; init; }

    [Description("order: the types to put first, in this order, by name; the others follow in their present order.")]
    public IReadOnlyList<string>? First { get; init; }
}

/// <summary>
/// Execution's work types (HVAC, paint, ...), through the work-type endpoints once confirmed. Types are found by name, as
/// the project types are. Renaming, archiving and deleting need the type's name typed on the card.
/// </summary>
public sealed class ProposeWorkTypeTool(IWorkTypeService types) : ProtonActionTool<WorkTypeInput, WorkTypeArgs>
{
    public override string Name => "propose_work_type";

    public override string Description =>
        "Propose a change to Execution's work types (HVAC, sanitary, paint, ...), the kinds of work a site's progress is " +
        "measured by: add one, rename it, archive it (it can no longer be picked; sites that have it keep it), restore it, " +
        "reorder the pick list, or delete one no site ever had. Types are named, not numbered. What one site has is " +
        "propose_site_progress.";

    public override string? OnlyInDomain => DomainCodes.Execution;

    public override ProtonActionRisk Risk => ProtonActionRisk.Medium;

    // add, rename, archive, restore, order and delete share one policy
    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.OfWrite<WorkTypesController>(nameof(WorkTypesController.Create));

    protected override async Task<(WorkTypeArgs, ProtonPreview, ProtonRef?)> ProposeAsync(
        WorkTypeInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var all = await types.ListAsync(true, cancellationToken);
        var before = WorkTypeText.Signature(all);
        var active = all.Where(t => !t.Archived).OrderBy(t => t.Position).ToList();
        switch (input.Step)
        {
            case ProtonLabelStep.Create:
            {
                var name = SettingsText.Clean(input.Name ?? string.Empty) ?? throw new ProtonToolInputException("Give the new work type's name.");
                WorkTypeText.RequireFree(all, name, null);
                return (new WorkTypeArgs(input.Step, null, before, new WorkTypeRequest { Name = name }, null),
                    new ProtonPreview($"Add the work type {name}", [new ProtonChange("Work type", null, name), new ProtonChange("Position", null, "last")],
                        "Sites can be given this work type from then on.", Area: "execution"),
                    null);
            }
            case ProtonLabelStep.Order:
            {
                var first = (input.First ?? []).Select(n => WorkTypeText.Find(active, n)).DistinctBy(t => t.Id).ToList();
                if (first.Count == 0)
                {
                    throw new ProtonToolInputException("Name the work types to put first, in the order wanted.");
                }

                var order = first.Concat(active.Where(t => first.All(f => f.Id != t.Id))).ToList();
                if (order.Select(t => t.Id).SequenceEqual(active.Select(t => t.Id)))
                {
                    throw new ProtonToolInputException("The work types are already in that order.");
                }

                return (new WorkTypeArgs(input.Step, null, before, null, new WorkTypeOrderRequest { Ids = order.Select(t => t.Id).ToList() }),
                    new ProtonPreview("Reorder the work types",
                        [new ProtonChange("Pick list", string.Join(", ", active.Select(t => t.Name)), string.Join(", ", order.Select(t => t.Name)))],
                        "Sites show their work types in this order too.", Area: "execution"),
                    null);
            }
        }

        var type = WorkTypeText.Find(all, input.Name ?? string.Empty);
        switch (input.Step)
        {
            case ProtonLabelStep.Rename:
            {
                var renamed = SettingsText.Clean(input.NewName ?? string.Empty) ?? throw new ProtonToolInputException("Give the new name.");
                if (renamed == type.Name)
                {
                    throw new ProtonToolInputException("The work type already has that name.");
                }

                WorkTypeText.RequireFree(all, renamed, type.Id);
                return (new WorkTypeArgs(input.Step, type.Id, before, new WorkTypeRequest { Name = renamed }, null),
                    new ProtonPreview($"Rename the work type {type.Name}", [new ProtonChange("Name", type.Name, renamed)],
                        "Every site that has it shows the new name.",
                        Confirm: ProtonConfirm.Typed, Phrase: type.Name, Area: "execution"),
                    null);
            }
            case ProtonLabelStep.Archive:
                if (type.Archived)
                {
                    throw new ProtonToolInputException($"{type.Name} is already archived.");
                }

                return (new WorkTypeArgs(input.Step, type.Id, before, null, null),
                    new ProtonPreview($"Archive the work type {type.Name}", [new ProtonChange("State", "In use", "Archived")],
                        "It can no longer be picked for a site; sites that have it keep it. It can be restored.",
                        Confirm: ProtonConfirm.Typed, Phrase: type.Name, Area: "execution"),
                    null);
            case ProtonLabelStep.Delete:
                if (type.InUse)
                {
                    throw new ProtonToolInputException($"Sites have {type.Name}, so it can't be deleted: archive it instead.");
                }

                return (new WorkTypeArgs(input.Step, type.Id, before, null, null),
                    new ProtonPreview($"Delete the work type {type.Name}", [new ProtonChange("Work type", type.Name, "Deleted")],
                        "No site ever had it. It is removed for good; a type with the same name can be added again later.",
                        Confirm: ProtonConfirm.Typed, Phrase: type.Name, Area: "execution", Irreversible: true),
                    null);
            default:
                if (!type.Archived)
                {
                    throw new ProtonToolInputException($"{type.Name} isn't archived.");
                }

                return (new WorkTypeArgs(input.Step, type.Id, before, null, null),
                    new ProtonPreview($"Restore the work type {type.Name}", [new ProtonChange("State", "Archived", "In use, last in the list")],
                        "It can be picked for sites again.", Area: "execution"),
                    null);
        }
    }

    protected override object? RequestOf(WorkTypeArgs args) => (object?)args.Name ?? args.Order;

    protected override async Task<ProtonActionDone> ExecuteAsync(WorkTypeArgs args, ProtonToolContext context, CancellationToken cancellationToken)
    {
        if (WorkTypeText.Signature(await types.ListAsync(true, cancellationToken)) != args.Before)
        {
            throw new BusinessRuleException(ErrorCodes.ProtonActionStale, "The work types changed since Proton proposed this. Ask again.");
        }

        switch (args.Step)
        {
            case ProtonLabelStep.Create:
                var added = await types.AddAsync(args.Name!, cancellationToken);
                return new ProtonActionDone($"Added the work type {added.Name}.", "work_type", added.Id, []);
            case ProtonLabelStep.Rename:
                var renamed = await types.RenameAsync(args.Id!.Value, args.Name!, cancellationToken);
                return new ProtonActionDone($"Renamed the work type to {renamed.Name}.", "work_type", renamed.Id, []);
            case ProtonLabelStep.Archive:
                var archived = await types.ArchiveAsync(args.Id!.Value, cancellationToken);
                return new ProtonActionDone($"Archived the work type {archived.Name}.", "work_type", archived.Id, []);
            case ProtonLabelStep.Restore:
                var restored = await types.RestoreAsync(args.Id!.Value, cancellationToken);
                return new ProtonActionDone($"Restored the work type {restored.Name}.", "work_type", restored.Id, []);
            case ProtonLabelStep.Delete:
                await types.DeleteAsync(args.Id!.Value, cancellationToken);
                return new ProtonActionDone("Deleted the work type.", "work_type", args.Id.Value, []);
            default:
                await types.OrderAsync(args.Order!, cancellationToken);
                return new ProtonActionDone("Reordered the work types.", "work_type", 0, []);
        }
    }

    // Execution's settings, where the list of work types is kept
    protected override ProtonResultPlace PlaceOf(WorkTypeArgs args, ProtonActionDone done)
        => ProtonResultPlace.InSettings(ProtonSettingsSection.Projects, DomainCodes.Execution);
}

internal static class WorkTypeText
{
    /// <summary>The types and their order: if any of it differs at Confirm, a type changed since the card.</summary>
    public static string Signature(IEnumerable<WorkTypeResponse> types)
        => string.Join(';', types.OrderBy(t => t.Id).Select(t => $"{t.Id}:{t.Name}:{t.Archived}:{t.Position}"));

    /// <summary>A type by name, whatever its case; the types that exist are named back when it isn't one.</summary>
    public static WorkTypeResponse Find(IReadOnlyList<WorkTypeResponse> types, string name)
        => types.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
           ?? throw new ProtonToolInputException(
               $"There is no work type called \"{name.Trim()}\". The types: {string.Join(", ", types.OrderBy(t => t.Position).Select(t => t.Archived ? $"{t.Name} (archived)" : t.Name))}.");

    /// <summary>Names are unique whatever their case, archived types included.</summary>
    public static void RequireFree(IReadOnlyList<WorkTypeResponse> types, string name, long? exceptId)
    {
        if (types.Any(t => t.Id != exceptId && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ProtonToolInputException($"There is already a work type called \"{name}\" (archived ones count too).");
        }
    }
}
