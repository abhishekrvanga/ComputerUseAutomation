using ComputerUse.Application.Surfaces;
using Microsoft.Playwright;

namespace ComputerUse.Infrastructure.Browser;

public sealed class PlaywrightComputerSurface : IComputerSurface, IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IBrowserContext? _context;
    private IPage? _page;

    public async Task StartAsync(bool headless = false, CancellationToken cancellationToken = default)
    {
        if (_page is not null) return;

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = headless });
        _context = await _browser.NewContextAsync();
        _page = await _context.NewPageAsync();
    }

    public async Task NavigateAsync(string url, CancellationToken cancellationToken = default)
    {
        EnsureStarted();
        await _page!.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
    }

    public async Task<SurfaceObservation> ObserveAsync(CancellationToken cancellationToken = default)
    {
        EnsureStarted();

        var visibleText = await _page!.Locator("body").InnerTextAsync();
        var actionableControls = await BuildActionableControlInventoryAsync();
        var observation = $"VISIBLE TEXT:\n{visibleText}\n\nACTIONABLE CONTROLS:\n{actionableControls}";

        return new SurfaceObservation(
            _page.Url,
            await _page.TitleAsync(),
            observation);
    }

    public async Task<SurfaceActionResult> ExecuteAsync(
        SurfaceAction action,
        CancellationToken cancellationToken = default)
    {
        EnsureStarted();

        if (string.IsNullOrWhiteSpace(action.Type))
            return new SurfaceActionResult(false, "Action type is required.");

        try
        {
            switch (action.Type.Trim().ToLowerInvariant())
            {
                case "navigate":
                    if (string.IsNullOrWhiteSpace(action.Value))
                        return new SurfaceActionResult(false, "URL is required for navigate actions.");
                    await NavigateAsync(action.Value, cancellationToken);
                    return new SurfaceActionResult(true, $"Navigated to '{action.Value}'.");

                case "type":
                {
                    if (action.Value is null)
                        return new SurfaceActionResult(false, "Value is required for type actions.");
                    var target = await ResolveTargetAsync(action, TargetKind.Input);
                    if (target is null) return Unresolved(action);
                    await target.FillAsync(action.Value, new LocatorFillOptions { Timeout = action.TimeoutMs });
                    return new SurfaceActionResult(true, $"Typed into '{DisplayTarget(action)}'.");
                }

                case "click":
                {
                    var target = await ResolveTargetAsync(action, TargetKind.Clickable);
                    if (target is null) return Unresolved(action);
                    await target.ClickAsync(new LocatorClickOptions { Timeout = action.TimeoutMs });
                    return new SurfaceActionResult(true, $"Clicked '{DisplayTarget(action)}'.");
                }

                case "read":
                {
                    var target = await ResolveTargetAsync(action, TargetKind.Readable);
                    if (target is null) return Unresolved(action);
                    var value = (await target.InnerTextAsync(new LocatorInnerTextOptions { Timeout = action.TimeoutMs })).Trim();
                    return new SurfaceActionResult(true, $"Read '{DisplayTarget(action)}'.", value);
                }

                case "wait":
                {
                    var target = await ResolveTargetAsync(action, TargetKind.Any);
                    if (target is null) return Unresolved(action);
                    await target.WaitForAsync(new LocatorWaitForOptions
                    {
                        State = WaitForSelectorState.Visible,
                        Timeout = action.TimeoutMs
                    });
                    return new SurfaceActionResult(true, $"Target '{DisplayTarget(action)}' became visible.");
                }

                case "assert":
                {
                    var target = await ResolveTargetAsync(action, TargetKind.Any);
                    if (target is null) return Unresolved(action);
                    await target.WaitForAsync(new LocatorWaitForOptions
                    {
                        State = WaitForSelectorState.Visible,
                        Timeout = action.TimeoutMs
                    });
                    return new SurfaceActionResult(true, $"Assertion passed for '{DisplayTarget(action)}'.");
                }

                default:
                    return new SurfaceActionResult(false, $"Unsupported action type '{action.Type}'.");
            }
        }
        catch (PlaywrightException ex)
        {
            return new SurfaceActionResult(false, ex.Message);
        }
    }

    public async Task<SurfaceSnapshot> CaptureSnapshotAsync(CancellationToken cancellationToken = default)
    {
        EnsureStarted();
        var screenshot = await _page!.ScreenshotAsync(new PageScreenshotOptions { FullPage = true });
        return new SurfaceSnapshot("image/png", screenshot);
    }

    private async Task<ILocator?> ResolveTargetAsync(SurfaceAction action, TargetKind kind)
    {
        var strategies = action.Targets is { Count: > 0 }
            ? action.Targets
            : string.IsNullOrWhiteSpace(action.Target)
                ? []
                : [new SurfaceTarget("auto", action.Target)];

        foreach (var strategy in strategies)
        {
            var locator = await ResolveStrategyAsync(strategy, kind);
            if (locator is not null) return locator;
        }

        return null;
    }

    private async Task<ILocator?> ResolveStrategyAsync(SurfaceTarget strategy, TargetKind kind)
    {
        var type = strategy.Type.Trim().ToLowerInvariant();

        // Context is authoritative for ambiguous clickable controls even if the model
        // chose text/role/auto instead of the explicit row strategy. This keeps the
        // executor robust while still requiring the context to come from the live UI.
        if (kind is TargetKind.Clickable or TargetKind.Any &&
            !string.IsNullOrWhiteSpace(strategy.Context))
        {
            var contextual = await ResolveClickableInRowAsync(strategy.Value, strategy.Context!);
            if (contextual is not null) return contextual;
        }

        if (type == "row")
        {
            if (string.IsNullOrWhiteSpace(strategy.Context)) return null;

            if (kind is TargetKind.Clickable or TargetKind.Any)
                return await ResolveClickableInRowAsync(strategy.Value, strategy.Context);

            var contextLiteral = ToXPathLiteral(strategy.Context.Trim());
            var row = _page!.Locator(
                $"xpath=//tr[./th[normalize-space(.)={contextLiteral}] or ./td[normalize-space(.)={contextLiteral}]]");
            if (await row.CountAsync() != 1) return null;

            var textTarget = row.GetByText(
                strategy.Value,
                new LocatorGetByTextOptions { Exact = true });

            return await textTarget.CountAsync() == 1 ? textTarget.First : null;
        }

        if (type == "css")
        {
            var css = _page!.Locator(strategy.Value);
            return await css.CountAsync() > 0 ? css.First : null;
        }

        if (type == "name")
        {
            var escaped = strategy.Value.Replace("'", "\\'");
            var byName = _page!.Locator($"[name='{escaped}']");
            return await byName.CountAsync() > 0 ? byName.First : null;
        }

        if (type == "label")
        {
            var byLabel = _page!.GetByLabel(strategy.Value, new PageGetByLabelOptions { Exact = true });
            if (await byLabel.CountAsync() > 0) return byLabel.First;

            // Legacy pages often display label-like text without using a semantic
            // <label>. Fall back to the generic resolver, which can use control
            // attributes and nearby structural text without application-specific rules.
            return await ResolveAutomaticAsync(strategy.Value, kind);
        }

        if (type == "text")
        {
            // For typing, visible text normally describes the input rather than being
            // the input itself (common in legacy table/form markup). Resolve the
            // associated control instead of returning a non-fillable text node.
            if (kind == TargetKind.Input)
                return await ResolveAutomaticAsync(strategy.Value, kind);

            var byText = _page!.GetByText(strategy.Value, new PageGetByTextOptions { Exact = true });
            return await byText.CountAsync() > 0 ? byText.First : null;
        }

        if (type == "role")
        {
            if (kind == TargetKind.Input && IsGenericInputRole(strategy.Value))
            {
                var uniqueTextbox = _page!.GetByRole(AriaRole.Textbox);
                if (await uniqueTextbox.CountAsync() == 1) return uniqueTextbox.First;
            }

            var role = kind == TargetKind.Input ? AriaRole.Textbox : AriaRole.Button;
            var byRole = _page!.GetByRole(role, new PageGetByRoleOptions { Name = strategy.Value, Exact = true });
            if (await byRole.CountAsync() > 0) return byRole.First;

            if (kind is TargetKind.Clickable or TargetKind.Any)
            {
                var link = _page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = strategy.Value, Exact = true });
                if (await link.CountAsync() > 0) return link.First;
            }

            // A model may correctly infer the semantic role while the legacy DOM
            // exposes no accessible name. Preserve the model's target text and let
            // the generic resolver try stable attributes/nearby structure.
            return await ResolveAutomaticAsync(strategy.Value, kind);
        }

        return await ResolveAutomaticAsync(strategy.Value, kind);
    }

    private async Task<ILocator?> ResolveAutomaticAsync(string target, TargetKind kind)
    {
        if (kind == TargetKind.Input)
        {
            var byLabel = _page!.GetByLabel(target, new PageGetByLabelOptions { Exact = true });
            if (await byLabel.CountAsync() > 0) return byLabel.First;

            var byPlaceholder = _page.GetByPlaceholder(target, new PageGetByPlaceholderOptions { Exact = true });
            if (await byPlaceholder.CountAsync() > 0) return byPlaceholder.First;

            var byRoleName = _page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = target, Exact = true });
            if (await byRoleName.CountAsync() == 1) return byRoleName.First;

            // LLMs may identify a control by its generic role (for example "textbox")
            // when the legacy page exposes no accessible name. If exactly one matching
            // control is visible, resolving the unique role is deterministic.
            if (IsGenericInputRole(target))
            {
                var uniqueTextbox = _page.GetByRole(AriaRole.Textbox);
                if (await uniqueTextbox.CountAsync() == 1) return uniqueTextbox.First;
            }

            var normalizedTarget = Normalize(target);
            var inputs = _page.Locator("input, textarea, select");
            for (var i = 0; i < await inputs.CountAsync(); i++)
            {
                var input = inputs.Nth(i);
                if (MatchesNormalized(await input.GetAttributeAsync("name"), normalizedTarget) ||
                    MatchesNormalized(await input.GetAttributeAsync("id"), normalizedTarget) ||
                    MatchesNormalized(await input.GetAttributeAsync("aria-label"), normalizedTarget) ||
                    MatchesNormalized(await input.GetAttributeAsync("placeholder"), normalizedTarget))
                    return input;
            }

            // Legacy forms frequently use table cells or plain text next to an input
            // instead of a semantic <label>. Resolve a unique input from the same
            // structural row/container as matching visible text. This remains generic:
            // the target text comes from the observation/agent, not application code.
            var structural = await ResolveInputByNearbyTextAsync(target);
            if (structural is not null) return structural;

            // Final generic fallback for sparse legacy forms. If the page exposes exactly
            // one visible, enabled editable control, it is unambiguous regardless of how
            // the reasoner described it (for example "Employee ID", "Employee ID input",
            // or "textbox"). Hidden anti-forgery fields are deliberately excluded.
            // This is page-agnostic: no application label, field name, or selector is
            // hardcoded into the resolver.
            var uniqueEditable = _page.Locator(
                "input:not([type='hidden']):visible:not([disabled]):not([readonly]), " +
                "textarea:visible:not([disabled]):not([readonly]), select:visible:not([disabled])");
            if (await uniqueEditable.CountAsync() == 1) return uniqueEditable.First;

            return null;
        }

        if (kind == TargetKind.Readable)
        {
            var header = _page!.Locator("th").GetByText(target, new LocatorGetByTextOptions { Exact = true });
            if (await header.CountAsync() > 0)
            {
                var cell = header.First.Locator("xpath=following-sibling::td[1]");
                if (await cell.CountAsync() > 0) return cell.First;
            }
        }

        var button = _page!.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = target, Exact = true });
        if (await button.CountAsync() > 0) return button.First;

        var link = _page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = target, Exact = true });
        if (await link.CountAsync() > 0) return link.First;

        var byText = _page.GetByText(target, new PageGetByTextOptions { Exact = true });
        return await byText.CountAsync() > 0 ? byText.First : null;
    }


    private async Task<string> BuildActionableControlInventoryAsync()
    {
        return await _page!.EvaluateAsync<string>("""
() => {
    const elements = Array.from(document.querySelectorAll(
        'input:not([type="hidden"]), textarea, select, button, a[href], [role="button"], [role="textbox"]'));

    const clean = value => (value || '').replace(/\s+/g, ' ').trim();
    const quote = value => JSON.stringify(clean(value));

    function rowContext(el) {
        const row = el.closest('tr');
        if (!row) return '';

        const cells = Array.from(row.querySelectorAll(':scope > th, :scope > td'));
        const controlCell = el.closest('th, td');
        const candidates = cells
            .filter(cell => cell !== controlCell)
            .map(cell => clean(cell.innerText || cell.textContent))
            .filter(Boolean);

        return candidates.length ? candidates[0] : '';
    }

    function nearbyText(el) {
        if (el.id) {
            const semanticLabel = document.querySelector(`label[for="${CSS.escape(el.id)}"]`);
            if (semanticLabel) return clean(semanticLabel.innerText || semanticLabel.textContent);
        }

        const wrappingLabel = el.closest('label');
        if (wrappingLabel) return clean(wrappingLabel.innerText || wrappingLabel.textContent);

        const row = el.closest('tr');
        if (row) {
            const cells = Array.from(row.querySelectorAll(':scope > th, :scope > td'));
            const controlCell = el.closest('th, td');
            const candidates = cells
                .filter(cell => cell !== controlCell)
                .map(cell => clean(cell.innerText || cell.textContent))
                .filter(Boolean);
            if (candidates.length) return candidates.join(' | ');
        }

        const parent = el.parentElement;
        if (parent) {
            const clone = parent.cloneNode(true);
            clone.querySelectorAll('input, textarea, select, button, a').forEach(node => node.remove());
            return clean(clone.textContent);
        }

        return '';
    }

    return elements.map((el, index) => {
        const tag = el.tagName.toLowerCase();
        const explicitRole = clean(el.getAttribute('role'));
        const inputType = tag === 'input' ? clean(el.getAttribute('type') || 'text') : '';
        const inferredRole = explicitRole ||
            (tag === 'button' ? 'button' :
             tag === 'a' ? 'link' :
             (tag === 'input' || tag === 'textarea') ? 'textbox' :
             tag === 'select' ? 'select' : tag);

        const parts = [`[${index}] role=${inferredRole}`];
        if (inputType) parts.push(`type=${inputType}`);

        const name = clean(el.getAttribute('name'));
        const id = clean(el.getAttribute('id'));
        const aria = clean(el.getAttribute('aria-label'));
        const placeholder = clean(el.getAttribute('placeholder'));
        const text = clean(el.innerText || el.textContent);
        const nearby = nearbyText(el);
        const context = rowContext(el);

        if (name) parts.push(`name=${quote(name)}`);
        if (id) parts.push(`id=${quote(id)}`);
        if (aria) parts.push(`ariaLabel=${quote(aria)}`);
        if (placeholder) parts.push(`placeholder=${quote(placeholder)}`);
        if (text) parts.push(`text=${quote(text)}`);
        if (nearby) parts.push(`nearby=${quote(nearby)}`);

        // Duplicate link/button text is common in legacy table UIs. Give the reasoner
        // an exact row-scoped target it can copy instead of forcing it to invent a
        // selector or repeatedly click ambiguous text.
        if ((inferredRole === 'link' || inferredRole === 'button') && text && context) {
            const duplicateCount = elements.filter(other => {
                const otherTag = other.tagName.toLowerCase();
                const otherRole = clean(other.getAttribute('role')) ||
                    (otherTag === 'button' ? 'button' : otherTag === 'a' ? 'link' : '');
                return otherRole === inferredRole && clean(other.innerText || other.textContent) === text;
            }).length;

            if (duplicateCount > 1)
                parts.push(`recommendedTarget=targetType:row,target:${quote(text)},targetContext:${quote(context)}`);
        }

        return parts.join(' | ');
    }).join('\n');
}
""");
    }


    private async Task<ILocator?> ResolveClickableInRowAsync(string target, string context)
    {
        // Exact cell matching avoids accidentally selecting a neighboring row whose
        // text merely contains the same words. The context originates from the live
        // observation and is therefore application-agnostic.
        var contextLiteral = ToXPathLiteral(context.Trim());
        var valueLiteral = ToXPathLiteral(target.Trim());

        var row = _page!.Locator(
            $"xpath=//tr[./th[normalize-space(.)={contextLiteral}] or ./td[normalize-space(.)={contextLiteral}]]");
        if (await row.CountAsync() != 1) return null;

        var clickable = row.Locator(
            $"xpath=.//a[normalize-space(.)={valueLiteral}] | .//button[normalize-space(.)={valueLiteral}] | .//input[(@type='button' or @type='submit') and @value={valueLiteral}]");

        return await clickable.CountAsync() == 1 ? clickable.First : null;
    }


    private async Task<ILocator?> ResolveInputByNearbyTextAsync(string target)
    {
        var normalizedTarget = Normalize(target.Trim().TrimEnd(':'));

        var rows = _page!.Locator("tr");
        ILocator? match = null;
        var matchCount = 0;

        for (var i = 0; i < await rows.CountAsync(); i++)
        {
            var row = rows.Nth(i);
            var cells = row.Locator("th, td");
            var rowMatches = false;

            for (var j = 0; j < await cells.CountAsync(); j++)
            {
                var text = (await cells.Nth(j).InnerTextAsync()).Trim().TrimEnd(':');
                if (Normalize(text).Equals(normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    rowMatches = true;
                    break;
                }
            }

            if (!rowMatches) continue;

            var rowInputs = row.Locator("input, textarea, select");
            if (await rowInputs.CountAsync() == 1)
            {
                match = rowInputs.First;
                matchCount++;
            }
        }

        if (matchCount == 1) return match;

        // Also support non-table legacy markup where prompt text and input share
        // a common parent container. Only accept a unique result.
        var textNodes = _page.GetByText(target.Trim().TrimEnd(':'), new PageGetByTextOptions { Exact = true });
        for (var i = 0; i < await textNodes.CountAsync(); i++)
        {
            var parent = textNodes.Nth(i).Locator("xpath=parent::*");
            var nearbyInputs = parent.Locator("input, textarea, select");
            if (await nearbyInputs.CountAsync() == 1)
            {
                match = nearbyInputs.First;
                matchCount++;
            }
        }

        return matchCount == 1 ? match : null;
    }

    private static bool IsGenericInputRole(string target) =>
        target.Trim().Equals("textbox", StringComparison.OrdinalIgnoreCase) ||
        target.Trim().Equals("input", StringComparison.OrdinalIgnoreCase) ||
        target.Trim().Equals("text box", StringComparison.OrdinalIgnoreCase);

    private static string ToXPathLiteral(string value)
    {
        if (!value.Contains('\'')) return $"'{value}'";
        if (!value.Contains('"')) return $"\"{value}\"";

        var parts = value.Split('\'');
        return "concat(" + string.Join(", \"'\", ", parts.Select(part => $"'{part}'")) + ")";
    }

    private static SurfaceActionResult Unresolved(SurfaceAction action) =>
        new(false, $"Unable to resolve target '{DisplayTarget(action)}'.");

    private static string DisplayTarget(SurfaceAction action) =>
        action.Targets?.FirstOrDefault()?.Value ?? action.Target ?? "(none)";

    private static bool MatchesNormalized(string? candidate, string normalizedTarget) =>
        !string.IsNullOrWhiteSpace(candidate) &&
        Normalize(candidate).Equals(normalizedTarget, StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string value) =>
        value.Replace(" ", string.Empty).Replace("-", string.Empty).Replace("_", string.Empty);

    private void EnsureStarted()
    {
        if (_page is null) throw new InvalidOperationException("The Playwright surface has not been started.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_context is not null) await _context.DisposeAsync();
        if (_browser is not null) await _browser.DisposeAsync();
        _playwright?.Dispose();
    }

    private enum TargetKind { Any, Input, Clickable, Readable }
}
