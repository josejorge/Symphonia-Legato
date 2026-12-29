// File: Program.cs
// Description: Application entry point — builds the service container (see Services/CompositionRoot.cs) and starts Avalonia.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.0.0

using Avalonia;
using SymphoniaLegato.Desktop;
using SymphoniaLegato.Desktop.Services;

var services = CompositionRoot.BuildServices();

AppBuilder
    .Configure(() => new App(services))
    .UsePlatformDetect()
    .WithInterFont()
    .LogToTrace()
    .StartWithClassicDesktopLifetime(args);
