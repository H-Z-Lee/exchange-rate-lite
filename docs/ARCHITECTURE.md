# Exchange Rate Lite Architecture

## Projects

- `ExchangeRateLite`: Avalonia UI shell, views, converters, behaviors, UI services, and DI composition.
- `ExchangeRateLite.Library`: domain models, service interfaces and implementations, navigation logic, storage, and view models.
- `ExchangeRateLite.UnitTest`: calculation, service, persistence, navigation, and view-model tests.

## Layering

Views contain XAML and only call `InitializeComponent()` in code-behind.
Page lifecycle commands and selection commands are invoked by reusable Avalonia attached behaviors.

ViewModels own page state, command validation, operation cancellation, and application flow.
All business, network, storage, clipboard, alert, time, and path dependencies are constructor-injected interfaces.

The Library project has no Avalonia dependency.

## Navigation

Navigation is divided into root, menu, and content services in the Library project.

- Root navigation selects initialization or the main shell.
- Menu navigation replaces the main content and menu selection.
- Content navigation pushes pages such as currency detail and parameterized comparison.

All target strings are held in navigation constant classes.
ViewModels receive parameters through `ViewModelBase.SetParameter`.
`MainViewModel` owns the content stack and cancels pending work when pages are replaced, pushed, or popped.

## View Resolution

`ViewLocator` maps `XxxViewModel` to `XxxView` by naming convention.
View instances are not cached, so each navigation receives a fresh visual tree while page ViewModels remain transient.

## Data and Services

Frankfurter v2 is accessed through `IFinancialDataClient`.
`ExchangeRateService` adds cache-first behavior, stale-cache startup fallback, request coalescing, range clipping, cache validation, and cancellation isolation.

SQLite stores rate cache entries, currency metadata, saved pairs, conversion history, and cart items.
Schema version 3 stores cart amounts and conversion history decimals as invariant text.
The upgrade preserves existing records and converts the numeric values already stored by SQLite.
`UserDataMigrationService` imports legacy database tables and preferences once per source path, records completion in `legacy_migration_state`, and reports non-blocking warnings to initialization.

Preferences are stored as JSON through `IPreferenceStorage`.
File access is asynchronous, serialized, and written with atomic replacement.

## Error Handling

Expected operation failures are exposed through ViewModel error and status properties.
Cancellation is treated as normal navigation behavior.
Unhandled and infrastructure exceptions are written to `app.log` by `IAppLogger`.
