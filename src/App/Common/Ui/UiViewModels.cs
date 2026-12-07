using Microsoft.AspNetCore.Http.Extensions;

namespace TavoSoft.App.Common.Ui;

public static class FlashTempDataKeys
{
    public const string Kind = "TavoSoft.Flash.Kind";
    public const string Message = "TavoSoft.Flash.Message";
}

public enum ButtonVariant
{
    Primary,
    Secondary,
    Danger,
    Ghost
}

public enum ButtonSize
{
    Standard,
    Compact,
    Icon
}

public sealed record ButtonModel(
    string Label,
    ButtonVariant Variant = ButtonVariant.Primary,
    ButtonSize Size = ButtonSize.Standard,
    string? Href = null,
    string Type = "button",
    string? Icon = null,
    string? HtmxGet = null,
    string? HtmxTarget = null,
    string? HtmxSwap = "innerHTML",
    string? ConfirmMessage = null,
    bool FullWidthOnMobile = false,
    bool ShowLoadingIndicator = false,
    string? CssClass = null,
    string? AriaLabel = null,
    IReadOnlyDictionary<string, string>? DataAttributes = null)
{
    public static ButtonModel Save(
        string label = "Save",
        bool fullWidthOnMobile = true,
        string? icon = "save") =>
        new(
            Label: label,
            Variant: ButtonVariant.Primary,
            Size: ButtonSize.Standard,
            Type: "submit",
            Icon: icon,
            FullWidthOnMobile: fullWidthOnMobile,
            ShowLoadingIndicator: true);

    public static ButtonModel Create(
        string label,
        string href,
        bool useModal = false,
        bool fullWidthOnMobile = false) =>
        new(
            Label: label,
            Variant: ButtonVariant.Primary,
            Size: ButtonSize.Standard,
            Href: href,
            Icon: "plus",
            HtmxGet: useModal ? href : null,
            HtmxTarget: useModal ? "#app-modal-body" : null,
            FullWidthOnMobile: fullWidthOnMobile);

    public static ButtonModel Edit(
        string href,
        bool useModal = false,
        string label = "Edit") =>
        new(
            Label: label,
            Variant: ButtonVariant.Secondary,
            Size: ButtonSize.Compact,
            Href: href,
            Icon: "edit",
            HtmxGet: useModal ? href : null,
            HtmxTarget: useModal ? "#app-modal-body" : null);

    public static ButtonModel Delete(
        string label = "Delete",
        string? confirmMessage = null,
        ButtonSize size = ButtonSize.Compact) =>
        new(
            Label: label,
            Variant: ButtonVariant.Danger,
            Size: size,
            Type: "submit",
            Icon: "trash",
            ConfirmMessage: confirmMessage);

    public static ButtonModel Cancel(
        string? href = null,
        bool closeModal = false,
        string label = "Cancel") =>
        new(
            Label: label,
            Variant: ButtonVariant.Secondary,
            Size: ButtonSize.Standard,
            Href: closeModal ? null : href,
            Type: "button",
            FullWidthOnMobile: true,
            DataAttributes: closeModal
                ? new Dictionary<string, string> { ["data-modal-close"] = "true" }
                : null);

    public static ButtonModel Filter(string label = "Apply") =>
        new(
            Label: label,
            Variant: ButtonVariant.Primary,
            Size: ButtonSize.Standard,
            Type: "submit",
            Icon: "filter",
            FullWidthOnMobile: false);

    public static ButtonModel Reset(string href, string label = "Reset") =>
        new(
            Label: label,
            Variant: ButtonVariant.Secondary,
            Size: ButtonSize.Standard,
            Href: href,
            Icon: "reset");

    public static ButtonModel SecondaryLink(
        string label,
        string href,
        string? icon = null,
        ButtonSize size = ButtonSize.Standard) =>
        new(
            Label: label,
            Variant: ButtonVariant.Secondary,
            Size: size,
            Href: href,
            Icon: icon);
}

public sealed record FormActionsModel(
    string SubmitLabel = "Save",
    ButtonVariant SubmitVariant = ButtonVariant.Primary,
    string? SubmitIcon = "save",
    string? CancelHref = null,
    string CancelLabel = "Cancel",
    bool IsModal = false,
    bool HideCancel = false);

public sealed record DateRangeFilterModel(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    string FromFieldName = "FromDate",
    string ToFieldName = "ToDate",
    string FromLabel = "From Date",
    string ToLabel = "To Date");

public sealed record PageHeaderModel(
    string Title,
    string? Subtitle = null,
    string? ActionLabel = null,
    string? ActionHref = null,
    bool ActionUseModal = false,
    string? BackHref = null,
    string? BackLabel = null,
    string? ActionIcon = "plus");

public sealed record EmptyStateModel(
    string Title,
    string Description,
    string? ActionLabel = null,
    string? ActionHref = null,
    bool ActionUseModal = false,
    string? ActionIcon = "plus");

public sealed record PaginationModel(
    int Page,
    int PageSize,
    int TotalCount,
    string BaseUrl,
    IReadOnlyDictionary<string, string?>? QueryParams = null,
    string? HtmxTarget = null)
{
    public int SafePageSize => Math.Max(1, PageSize);
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)SafePageSize);
    public bool IsOutOfRange => TotalCount > 0 && Page > TotalPages;
    public bool HasPrevious => Page > 1 && !IsOutOfRange;
    public bool HasNext => Page < TotalPages;
    public int StartItem => TotalCount == 0 || IsOutOfRange ? 0 : ((Page - 1) * SafePageSize) + 1;
    public int EndItem => TotalCount == 0 || IsOutOfRange ? 0 : Math.Min(TotalCount, Page * SafePageSize);

    public string BuildPageUrl(int targetPage)
    {
        QueryBuilder qb = new();
        if (QueryParams is not null)
        {
            foreach (KeyValuePair<string, string?> kvp in QueryParams)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Value))
                {
                    qb.Add(kvp.Key, kvp.Value);
                }
            }
        }

        qb.Add("Page", targetPage.ToString(System.Globalization.CultureInfo.InvariantCulture));
        qb.Add("PageSize", SafePageSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return $"{BaseUrl}{qb.ToQueryString()}";
    }
}
