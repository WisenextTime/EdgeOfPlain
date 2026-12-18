using System;

namespace EdgeOfPlain.Core.Definitions;

public class ContentResolutionException(string message) : InvalidOperationException(message);