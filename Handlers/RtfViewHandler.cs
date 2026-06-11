using Microsoft.Maui.Handlers;

#if ANDROID
using PlatformView = Android.Widget.TextView;
#elif IOS || MACCATALYST
using PlatformView = UIKit.UITextView;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.RichEditBox;
#else
using PlatformView = System.Object;
#endif

namespace Plugin.RTFView.Handlers;

/// <summary>
/// Maps the cross-platform <see cref="RtfView"/> onto each platform's native text view.
/// </summary>
public partial class RtfViewHandler : ViewHandler<RtfView, PlatformView>
{
	/// <summary>Property mapper wiring <see cref="RtfView"/> members to platform updates.</summary>
	public static IPropertyMapper<RtfView, RtfViewHandler> Mapper =
		new PropertyMapper<RtfView, RtfViewHandler>(ViewMapper)
		{
			[nameof(RtfView.RtfSource)] = MapRtfSource,
		};

	/// <summary>Creates a handler using the default <see cref="Mapper"/>.</summary>
	public RtfViewHandler() : base(Mapper)
	{
	}

	/// <summary>Creates a handler using the supplied mapper, or the default <see cref="Mapper"/> when null.</summary>
	public RtfViewHandler(IPropertyMapper? mapper) : base(mapper ?? Mapper)
	{
	}

#if ANDROID
	/// <inheritdoc/>
	protected override PlatformView CreatePlatformView()
		=> new(Context);

	static void MapRtfSource(RtfViewHandler handler, RtfView view)
	{
		var rtf = view.RtfSource;
		if (string.IsNullOrEmpty(rtf))
		{
			handler.PlatformView.Text = string.Empty;
			return;
		}

		try
		{
			handler.PlatformView.TextFormatted = RtfToSpannable.Convert(rtf);
		}
		catch (System.Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"[RtfView] Failed to parse RTF: {ex.Message}");
			handler.PlatformView.Text = string.Empty;
		}
	}
#elif IOS || MACCATALYST
	/// <inheritdoc/>
	protected override PlatformView CreatePlatformView()
		=> new()
		{
			Editable = false,
			ScrollEnabled = true,
			BackgroundColor = UIKit.UIColor.Clear,
		};

	static void MapRtfSource(RtfViewHandler handler, RtfView view)
	{
		var rtf = view.RtfSource;
		if (string.IsNullOrEmpty(rtf))
		{
			handler.PlatformView.AttributedText = new Foundation.NSAttributedString(string.Empty);
			return;
		}

		using var data = Foundation.NSData.FromString(rtf, Foundation.NSStringEncoding.UTF8);
		var options = new Foundation.NSAttributedStringDocumentAttributes
		{
			DocumentType = Foundation.NSDocumentType.RTF,
		};

		var attributed = Foundation.NSAttributedString.Create(data, options, out var error);

		if (error is not null || attributed is null)
		{
			System.Diagnostics.Debug.WriteLine($"[RtfView] Failed to parse RTF: {error?.LocalizedDescription}");
			return;
		}

		handler.PlatformView.AttributedText = attributed;
	}
#elif WINDOWS
	/// <inheritdoc/>
	protected override PlatformView CreatePlatformView()
		=> new()
		{
			IsReadOnly = true,
			BorderThickness = new Microsoft.UI.Xaml.Thickness(0),
			Background = null,
		};

	static void MapRtfSource(RtfViewHandler handler, RtfView view)
	{
		var document = handler.PlatformView.Document;
		var rtf = view.RtfSource;

		if (string.IsNullOrEmpty(rtf))
		{
			document.SetText(Microsoft.UI.Text.TextSetOptions.None, string.Empty);
			return;
		}

		try
		{
			document.SetText(Microsoft.UI.Text.TextSetOptions.FormatRtf, rtf);
		}
		catch (System.Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"[RtfView] Failed to parse RTF: {ex.Message}");
			document.SetText(Microsoft.UI.Text.TextSetOptions.None, string.Empty);
		}
	}
#else
	/// <inheritdoc/>
	protected override PlatformView CreatePlatformView() => new();

	static void MapRtfSource(RtfViewHandler handler, RtfView view)
	{
	}
#endif
}
