using System.Reflection;

namespace BoldingText.Core;

/// <summary>The name shown to users. It is set once, in Directory.Build.props.</summary>
public static class ProductInfo
{
    public static string DisplayName { get; } =
        typeof(ProductInfo).Assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "BoldingText";
}
