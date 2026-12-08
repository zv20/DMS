# App Font-Size Presets Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add persisted Small, Default, Large, and Extra large typography presets for the DMS application UI without changing template, print, PDF, or export typography.

**Architecture:** A small shared model normalizes the four persisted preset identifiers and provides their UI scale. `DatabaseService` persists the value with existing app settings; `AppearanceService` updates app-only typography resources. Settings exposes the four choices as a standard single-choice control and applies each saved choice immediately.

**Tech Stack:** C# / .NET 10, WinUI 3, XAML resources, SQLite, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-08-app-font-size-presets-design.md`

## Global Constraints

- The choices are exactly Small, Default, Large, and Extra large.
- Default preserves the current UI typography.
- Template Builder document typography, print/PDF output, and exported images must not change.
- No release is created; commit and push the verified work to `future`.

## Review Focus

- Missing existing `app_font_size` data restores the Default choice; test in `AppearanceSettingsTests`.
- An unsupported stored or submitted value normalizes to Default; test the model and database round-trip.
- Every named preset persists and restores unchanged; test all four values.
- A failed settings save leaves the selected visual choice at the previously saved value; verify from the Settings handler's rollback path.
- Font-size changes affect only application XAML resources, not `TemplateRenderer` or template/document models; inspect the final diff.

---

### Task 1: Persist and apply UI typography presets

**Files:**
- Create: `DMS/Models/AppFontSize.cs`
- Modify: `DMS/Models/AppSettings.cs`
- Modify: `DMS/Services/DatabaseService.cs`
- Modify: `DMS/Services/AppearanceService.cs`
- Modify: `DMS/App.xaml`
- Modify: `DMS/App.xaml.cs`
- Modify: `DMS/Views/SettingsPage.xaml`
- Modify: `DMS/Views/SettingsPage.xaml.cs`
- Modify: `DMS/Strings/en-US/Resources.resw`
- Modify: `DMS/Strings/bg-BG/Resources.resw`
- Modify: application-only XAML files that hard-code text roles
- Test: `DMS.Tests/AppearanceSettingsTests.cs`

**Interfaces:**
- Consumes: `AppSettings` and the `settings` key/value table.
- Produces: `AppFontSize.Normalize(string?)`, `AppFontSize.Scale(string?)`, and `AppearanceService.ApplyFontSize(string?)` for startup and settings-page use.

- [ ] **Step 1: Write failing persistence and normalization tests**

Add `AppFontSizeDefaultsAndNormalizesUnsupportedValues` and a theory that saves then reloads Small, Default, Large, and Extra large. Assert legacy settings read as Default and invalid stored values normalize to Default.

- [ ] **Step 2: Run the focused test project to verify failure**

Run: `dotnet test DMS.Tests/DMS.Tests.csproj --filter "FullyQualifiedName~AppearanceSettingsTests"`

Expected: FAIL because `AppFontSize` and its persisted setting do not yet exist.

- [ ] **Step 3: Implement the persisted model and database mapping**

Create `AppFontSize` with the four stable identifiers and a normalized proportional scale that keeps Default at `1.0`. Add `AppSettings.FontSize`, parse `app_font_size` while loading, and write its normalized value while saving.

- [ ] **Step 4: Run the focused test project to verify persistence passes**

Run: `dotnet test DMS.Tests/DMS.Tests.csproj --filter "FullyQualifiedName~AppearanceSettingsTests"`

Expected: PASS for the new appearance-setting cases.

- [ ] **Step 5: Implement application-only typography resources and selector**

Add semantic app typography resources for normal content and existing text roles. Make `AppearanceService.ApplyFontSize(string?)` update those resources and the standard control content size. Apply it during `App.ApplyUserSettings`. Replace application-interface hard-coded text sizes with the matching resources, but do not change document-model, template-renderer, print/PDF, or exported-image code. Add a localized four-choice `RadioButtons` selector in Settings and persist/apply changes immediately, restoring the old selection if saving fails.

- [ ] **Step 6: Run formatting, focused tests, and project build checks**

Run: `git diff --check` and the focused appearance tests. Run the repository-compatible build/test command where the required Windows target is available; otherwise record the host limitation without treating it as a pass.

- [ ] **Step 7: Review the completed diff and commit**

Confirm only application UI typography changed, localization covers both languages, Default remains the current visual baseline, and no template/export files changed. Commit the implementation and its tests with `feat: add app font size presets`.

- [ ] **Step 8: Push the verified commit to `origin/future`**

Confirm `future` is the checked-out target branch, then push the commit without creating a tag or release.
