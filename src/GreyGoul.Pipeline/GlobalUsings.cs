global using System;
global using System.Diagnostics;
global using System.Globalization;

global using Ardalis.GuardClauses;

global using greyGhoul.pipeline.consoleWriter;
global using greyGhoul.pipeline.exceptions;
global using greyGhoul.pipeline.extensions;
global using greyGhoul.pipeline.middleware;
global using greyGhoul.pipeline.staging;

global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging;

global using Polly;
global using Polly.Retry;

global using Spectre.Console;
global using Spectre.Console.Rendering;
