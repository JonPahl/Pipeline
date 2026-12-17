global using System.Collections;
global using System.ComponentModel.DataAnnotations;
global using System.Reflection;

global using greyGhoul.pipeline;
global using greyGhoul.pipeline.consoleWriter;
global using greyGhoul.pipeline.exceptions;
global using greyGhoul.pipeline.extensions;
global using greyGhoul.pipeline.middleware;
global using greyGhoul.pipeline.staging;

global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;

global using Moq;

global using Polly;
global using Polly.Retry;

global using Spectre.Console;

global using ValidationResult = System.ComponentModel.DataAnnotations.ValidationResult;
