using FluentValidation;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.Validators.Clients;
using ID_Indetails.api.Validators.Common;

namespace ID_Indetails.api.Validators.Execution;

public sealed class WorkTypeRequestValidator : AbstractValidator<WorkTypeRequest>
{
    public WorkTypeRequestValidator()
    {
        RuleFor(x => x.Name).ClientText("Name", WorkTypeRules.MaxName, required: true);
    }
}

public sealed class WorkTypeOrderRequestValidator : AbstractValidator<WorkTypeOrderRequest>
{
    public WorkTypeOrderRequestValidator()
    {
        RuleFor(x => x.Ids).NotNull().WithMessage("List the work types in their new order.");
    }
}

public sealed class SetSiteWorkItemsRequestValidator : AbstractValidator<SetSiteWorkItemsRequest>
{
    public SetSiteWorkItemsRequestValidator()
    {
        RuleFor(x => x.SiteDeadline).NotNull().WithMessage("Give the site its deadline.");
        RuleFor(x => x.Items).Must(items => items is { Count: > 0 and <= WorkItemRules.MaxItems })
            .WithMessage($"Pick between 1 and {WorkItemRules.MaxItems} work types.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.WorkTypeId).GreaterThan(0).WithMessage("Pick a work type.");
            item.RuleFor(x => x.Deadline).NotNull().WithMessage("Give it a deadline.");
            item.RuleFor(x => x.ProgressPct).InclusiveBetween(0, 100).When(x => x.ProgressPct is not null)
                .WithMessage("Progress is a whole percentage from 0 to 100.");
        });
    }
}

public sealed class CorrectWorkItemRequestValidator : AbstractValidator<CorrectWorkItemRequest>
{
    public CorrectWorkItemRequestValidator()
    {
        RuleFor(x => x.ProgressPct).InclusiveBetween(0, 100).WithMessage("Progress is a whole percentage from 0 to 100.");
        RuleFor(x => x.Reason).ClientText("The reason", WorkItemRules.MaxReasonLength, required: true);
    }
}
