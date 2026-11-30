---
name: nativeui
description: Guide for building cross-platform .NET 10 UI apps and libraries using NativeUI NuGet packages (Desktop Skia + Web HTML DOM/SSR). Use in external repositories consuming NativeUI.*.
---

# NativeUI App & Library Guide

Use this skill when building applications or component libraries with **NativeUI** (`net10.0`) via NuGet packages.

## 1. NuGet Packages

### Shared UI / Component Library
- `NativeUI.Core` — `BindableObject`, `BindableProperty`, `CompiledBinding`, `INotifyPropertyChanged` helpers, layout/media primitives, `[ContentProperty]`, `[MemberPathTarget]`.
- `NativeUI.Controls` — All shared controls (`View`, `Control`, `UIElement`, `Text`, `Input`, `Textarea`, `Button`, `CheckBox`, `RadioButton`, `Switch`, `Toggle`, `Select`, `ScrollView`, `StackPanel`, `Grid`, `TabControl`, `Table`, `VirtualizedTable`, `List`, `VirtualizedList`, `Dialog`, `Sheet`, `Accordion`, `RichTextBlock`, `CodeBlock`, `Image`, `Avatar`, `Badge`, `ProgressBar`, etc.).
- `NativeUI.Css` & `NativeUI.Xaml` — Runtime style/XAML support types.
- `NativeUI.Markdown` *(optional)* — `MarkdownParser` + `RichTextBlockMarkdownExtensions.SetMarkdown(...)`.
- **Build & Source Generators** (mark `PrivateAssets="all"` in library projects):
  - `NativeUI.Build`
  - `NativeUI.Xaml.Compiler`
  - `NativeUI.Css.Compiler`
  - `NativeUI.Web.Compiler` *(for Web/SSR projects)*
  - `NativeUI.Markdown.Compiler` *(optional, for `.md` files)*

### Platform Hosts
- **macOS Desktop**: `NativeUI.Controls.MacOS` (+ `NativeUI.DevTools` for `DEBUG`).
- **Web (WASM)**: `NativeUI.Controls.Web`.
- **Web SSR Server**: `NativeUI.Controls.Web.Server`.

### Inspecting Exact Signatures
Every `NativeUI.*` NuGet package ships XML docs at:
`~/.nuget/packages/nativeui.<name>/<version>/lib/net10.0/NativeUI.<Name>.xml`
Read those `.xml` files whenever you need exact property, event, or method signatures.

---

## 2. XAML Views & Compiled Bindings

Pair `MyView.xaml` + `MyView.xaml.cs` + `MyView.xaml.css`:

```xml
<View xmlns="urn:nativeui"
      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
      xmlns:local="clr-namespace:MyApp"
      x:Class="MyApp.MainView"
      x:DataType="local:MainViewModel"
      Class="page">
    <Text Class="title" Value="{Binding Title}" />
    <Input Value="{Binding Query, Mode=TwoWay}" Placeholder="Search..." />
    <Button Text="Run" Command="{Binding RunCommand}" />
</View>
```

- Always set `x:DataType` on the root (and `DataType` on `<DataTemplate DataType="local:Item">`) so `NativeUI.Xaml.Compiler` emits AOT-safe `CompiledBinding.Create(...)` with zero reflection.
- Use `x:Name="MyPart"` to generate strongly typed fields in the partial class.
- For sortable `TableColumn`s in XAML, `SortMemberPath="Name"` paired with `<TableColumn.CellTemplate><DataTemplate DataType="local:Row">` automatically emits `SortKeySelector` at compile time.

---

## 3. CSS Styling (`*.xaml.css`)

- Stylesheets paired as `MyView.xaml.css` are compiled at build time into generated C# (`AttachStyles`) and scoped per view.
- Standard CSS layout & visual rules work (`display: flex`, `display: grid`, `gap`, `padding`, `margin`, `background-color`, `color`, `border`, `border-width`, `border-color`, `border-radius`, `align-items`, `justify-content`, `:hover`, `:focus`, `:disabled`).
- Theme variables use `@media (prefers-color-scheme: dark)` and CSS custom properties (`var(--...)`).
- Style inner control parts with `::part(...)` and state attributes (`[data-selected]`, `[data-open]`, `[data-streaming]`, `[data-status="..."]`).

---

## 4. Custom Controls (`Control` + `DefinePart`)

```csharp
public class MyCard : Control
{
    private Text _title = null!;

    public override string TagName => "my-card";

    protected override void BuildTemplate()
    {
        _title = DefinePart("title", new Text());
        Children.Add(_title);
    }
}
```

---

## 5. Platform Entry Points

### macOS Desktop (`Program.cs`)
```csharp
using NativeUI.Controls.MacOS;
using MyApp;

MainView view = new() { DataContext = new MainViewModel() };
using Window window = new()
{
    Title = "My App",
    Width = 1140,
    Height = 840,
    Content = view
};

MacOSHost host = new();
host.Run(window);
```

### WebAssembly Client (`Program.cs`)
```csharp
using NativeUI.Controls.Web;
using MyApp;

WebHost.MapViews(NativeUIRoutes.Entries);
WebHost.MapView("/", static () => new MainView { DataContext = new MainViewModel() });

await WebHost.HydrateAsync();
```

### Web SSR Server (`Program.cs`)
```csharp
using NativeUI.Controls.Web.Server;
using MyApp;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
WebApplication app = builder.Build();

app.MapStaticAssets();
app.MapView<MainView>(() => new MainView());
app.MapViews();

app.Run();
```
