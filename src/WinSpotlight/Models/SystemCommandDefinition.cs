using System;

namespace WinSpotlight.Models;

public sealed record SystemCommandDefinition(
    string Trigger,
    string Title,
    string Description,
    string GlyphPathData,
    Action Execute,
    bool RequiresConfirmation = false);
