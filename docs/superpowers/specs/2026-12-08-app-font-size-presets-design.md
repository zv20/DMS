# App font-size presets

## Intent

Let a person make DMS easier to read without changing the size or layout of
printed and exported menu templates.

## Goals

- Add four choices in **Settings → Language and appearance**: Small, Default,
  Large, and Extra large.
- Apply the selected size immediately to DMS's application interface.
- Persist the choice with the other app settings and restore it at startup.
- Preserve the current interface as the Default choice.

## Non-goals

- Do not alter template-builder, print, PDF, or exported-image typography.
- Do not add per-page or per-control typography controls in this change.
- Do not change Windows' system text-size setting.

## Approaches

1. **Preset choices — selected.** Four named, bounded choices are quick to
   understand, avoid broken layouts from arbitrary extremes, and give us a
   stable base for later refinement.
2. **Numeric slider.** Gives more precision but needs range, increment, and
   layout decisions before we know which sizes are useful.
3. **Use Windows' text-size preference only.** Requires no app setting but
   does not give DMS its own Appearance control.

## Implementation outline

Store a UI-only scale setting with the existing SQLite-backed app settings.
Apply it to reusable interface typography resources so normal body text and
related headings grow consistently while document-rendering code remains
untouched. The Appearance controls will update and save it immediately, with a
safe rollback if saving fails.

## Later extension

If the presets prove useful, the stored scale can be replaced or supplemented
with separate typography controls for particular interface roles, without
changing template/export typography.
