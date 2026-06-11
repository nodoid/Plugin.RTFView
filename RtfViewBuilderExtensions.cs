using Plugin.RTFView.Handlers;

namespace Plugin.RTFView;

/// <summary>
/// Registration helpers for the RTF view plugin.
/// </summary>
public static class RtfViewBuilderExtensions
{
	/// <summary>
	/// Registers the <see cref="RtfView"/> handler. Call from <c>MauiProgram.CreateMauiApp</c>:
	/// <code>builder.UseMauiApp&lt;App&gt;().UseRtfView();</code>
	/// </summary>
	public static MauiAppBuilder UseRtfView(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<RtfView, RtfViewHandler>());

		return builder;
	}
}
