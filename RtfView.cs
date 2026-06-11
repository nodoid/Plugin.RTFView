namespace Plugin.RTFView;

/// <summary>
/// A cross-platform control that renders Rich Text Format (RTF) content.
/// </summary>
public class RtfView : View
{
	/// <summary>Bindable property backing <see cref="RtfSource"/>.</summary>
	public static readonly BindableProperty RtfSourceProperty = BindableProperty.Create(
		propertyName: nameof(RtfSource),
		returnType: typeof(string),
		declaringType: typeof(RtfView),
		defaultValue: null);

	/// <summary>
	/// Gets or sets the raw RTF markup to render.
	/// </summary>
	public string? RtfSource
	{
		get => (string?)GetValue(RtfSourceProperty);
		set => SetValue(RtfSourceProperty, value);
	}
}
