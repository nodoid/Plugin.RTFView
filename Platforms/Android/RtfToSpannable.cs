using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Android.Text;
using Android.Text.Style;
using AColor = Android.Graphics.Color;
using ALayout = Android.Text.Layout;

namespace Plugin.RTFView.Handlers;

/// <summary>
/// Minimal, dependency-free RTF reader that converts a pragmatic subset of RTF into an
/// Android <see cref="ISpanned"/>. Supports groups, bold/italic/underline, foreground and
/// background colours (<c>\cf</c>/<c>\cb</c>/<c>\highlight</c> via the <c>\colortbl</c>),
/// font family (<c>\f</c> via the <c>\fonttbl</c>), font size (<c>\fs</c>), paragraph
/// alignment (<c>\ql \qc \qr \qj</c>), paragraph and line breaks, tabs, escaped characters,
/// <c>\'xx</c> hex bytes and <c>\uN</c> Unicode.
///
/// Not supported (degrade to plain/unaligned text): lists, tables, embedded images
/// (<c>\pict</c>/<c>\object</c>), indents/spacing, tab stops, and superscript/subscript.
/// These do not map cleanly onto a <c>TextView</c>'s span model.
/// </summary>
static class RtfToSpannable
{
	enum Destination
	{
		Normal,
		ColorTable,
		FontTable,
		Ignore,
	}

	sealed class GroupState
	{
		public bool Bold;
		public bool Italic;
		public bool Underline;
		public int UnicodeSkip = 1;
		public Destination Dest = Destination.Normal;

		public int ForeColorIndex = -1;
		public int BackColorIndex = -1;
		public int FontSizeHalfPoints;   // 0 = unset
		public int FontIndex = -1;

		public GroupState Clone() => (GroupState)MemberwiseClone();
	}

	// Destinations whose contents are never rendered (and that we don't otherwise parse).
	static readonly HashSet<string> IgnoredDestinations = new()
	{
		"stylesheet", "info", "pict", "object",
		"header", "footer", "headerl", "footerl", "headerr", "footerr",
		"headerf", "footerf", "generator", "themedata", "datastore",
	};

	public static ISpanned Convert(string rtf)
	{
		var sb = new SpannableStringBuilder();
		if (string.IsNullOrEmpty(rtf))
			return sb;

		var stack = new Stack<GroupState>();
		var state = new GroupState();
		var pending = new StringBuilder();
		int i = 0;
		int n = rtf.Length;

		// Colour table: index -> colour (null = "auto"/default). \colortbl's leading ';' is index 0.
		var colors = new List<AColor?>();
		int colR = 0, colG = 0, colB = 0;
		bool colHasComponents = false;

		// Font table: index -> family name.
		var fonts = new Dictionary<int, string>();
		int tableFontIndex = 0;
		var fontName = new StringBuilder();

		// Paragraph alignment is tracked outside the group stack and applied at paragraph breaks.
		var alignment = ALayout.Alignment.AlignNormal;
		int paragraphStart = 0;

		AColor? ColorAt(int index) =>
			index >= 0 && index < colors.Count ? colors[index] : null;

		void Flush()
		{
			if (pending.Length == 0)
				return;

			if (state.Dest == Destination.Normal)
			{
				int start = sb.Length();
				sb.Append(new Java.Lang.String(pending.ToString()));
				int end = sb.Length();

				if (state.Bold)
					sb.SetSpan(new StyleSpan(Android.Graphics.TypefaceStyle.Bold), start, end, SpanTypes.ExclusiveExclusive);
				if (state.Italic)
					sb.SetSpan(new StyleSpan(Android.Graphics.TypefaceStyle.Italic), start, end, SpanTypes.ExclusiveExclusive);
				if (state.Underline)
					sb.SetSpan(new UnderlineSpan(), start, end, SpanTypes.ExclusiveExclusive);

				if (ColorAt(state.ForeColorIndex) is { } fore)
					sb.SetSpan(new ForegroundColorSpan(fore), start, end, SpanTypes.ExclusiveExclusive);
				if (ColorAt(state.BackColorIndex) is { } back)
					sb.SetSpan(new BackgroundColorSpan(back), start, end, SpanTypes.ExclusiveExclusive);

				if (state.FontSizeHalfPoints > 0)
				{
					// RTF \fs is half-points; convert points -> CSS px (96/72) and apply as density-independent.
					int dp = (int)Math.Round(state.FontSizeHalfPoints * 2.0 / 3.0);
					if (dp > 0)
						sb.SetSpan(new AbsoluteSizeSpan(dp, dip: true), start, end, SpanTypes.ExclusiveExclusive);
				}

				if (state.FontIndex >= 0 && fonts.TryGetValue(state.FontIndex, out var family) && family.Length > 0)
					sb.SetSpan(new TypefaceSpan(family), start, end, SpanTypes.ExclusiveExclusive);
			}

			pending.Clear();
		}

		void EndParagraph()
		{
			int end = sb.Length();
			if (alignment != ALayout.Alignment.AlignNormal && end > paragraphStart)
				sb.SetSpan(new AlignmentSpanStandard(alignment!), paragraphStart, end, SpanTypes.Paragraph);
			paragraphStart = end;
		}

		void FinalizeColor()
		{
			colors.Add(colHasComponents ? new AColor(colR, colG, colB) : (AColor?)null);
			colR = colG = colB = 0;
			colHasComponents = false;
		}

		void FinalizeFont()
		{
			var name = fontName.ToString().Trim();
			if (name.Length > 0)
				fonts[tableFontIndex] = name;
			fontName.Clear();
		}

		while (i < n)
		{
			char c = rtf[i];

			if (c == '{')
			{
				Flush();
				stack.Push(state);
				state = state.Clone();
				i++;
			}
			else if (c == '}')
			{
				Flush();
				if (state.Dest == Destination.FontTable)
					FinalizeFont();
				state = stack.Count > 0 ? stack.Pop() : new GroupState();
				i++;
			}
			else if (c == '\r' || c == '\n')
			{
				i++;
			}
			else if (c == ';' && state.Dest == Destination.ColorTable)
			{
				FinalizeColor();
				i++;
			}
			else if (c == ';' && state.Dest == Destination.FontTable)
			{
				FinalizeFont();
				i++;
			}
			else if (c == '\\')
			{
				i++;
				if (i >= n)
					break;

				char ctrl = rtf[i];

				if (ctrl == '\\' || ctrl == '{' || ctrl == '}')
				{
					if (state.Dest == Destination.Normal)
						pending.Append(ctrl);
					i++;
				}
				else if (ctrl == '*')
				{
					state.Dest = Destination.Ignore;
					i++;
				}
				else if (ctrl == '\'')
				{
					if (i + 2 < n &&
						int.TryParse(rtf.Substring(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int b))
					{
						AppendChar((char)b);
						i += 3;
					}
					else
					{
						i++;
					}
				}
				else if (char.IsLetter(ctrl))
				{
					i = HandleKeyword(i);
				}
				else
				{
					i++;
				}
			}
			else
			{
				AppendChar(c);
				i++;
			}
		}

		Flush();
		EndParagraph();
		return sb;

		// Routes a literal character to the active destination.
		void AppendChar(char ch)
		{
			switch (state.Dest)
			{
				case Destination.Normal:
					pending.Append(ch);
					break;
				case Destination.FontTable:
					fontName.Append(ch);
					break;
				// ColorTable / Ignore: literal characters are discarded.
			}
		}

		// Parses one alphabetic control word (starting at the letter index), applies it,
		// and returns the index of the next unconsumed character.
		int HandleKeyword(int idx)
		{
			int wordStart = idx;
			while (idx < n && char.IsLetter(rtf[idx]))
				idx++;
			string word = rtf.Substring(wordStart, idx - wordStart);

			bool negative = false;
			if (idx < n && rtf[idx] == '-')
			{
				negative = true;
				idx++;
			}

			int paramStart = idx;
			while (idx < n && char.IsDigit(rtf[idx]))
				idx++;

			bool hasParam = idx > paramStart;
			int param = hasParam ? int.Parse(rtf.Substring(paramStart, idx - paramStart), CultureInfo.InvariantCulture) : 0;
			if (negative)
				param = -param;

			if (idx < n && rtf[idx] == ' ')
				idx++;

			switch (word)
			{
				case "colortbl":
					state.Dest = Destination.ColorTable;
					break;
				case "fonttbl":
					state.Dest = Destination.FontTable;
					break;

				case "red":
					colR = Clamp(param);
					colHasComponents = true;
					break;
				case "green":
					colG = Clamp(param);
					colHasComponents = true;
					break;
				case "blue":
					colB = Clamp(param);
					colHasComponents = true;
					break;

				case "f":
					if (state.Dest == Destination.FontTable)
					{
						FinalizeFont();
						tableFontIndex = param;
					}
					else if (hasParam)
					{
						Flush();
						state.FontIndex = param;
					}
					break;

				case "b":
					Flush();
					state.Bold = !hasParam || param != 0;
					break;
				case "i":
					Flush();
					state.Italic = !hasParam || param != 0;
					break;
				case "ul":
					Flush();
					state.Underline = !hasParam || param != 0;
					break;
				case "ulnone":
					Flush();
					state.Underline = false;
					break;
				case "cf":
					Flush();
					state.ForeColorIndex = param;
					break;
				case "cb":
				case "highlight":
					Flush();
					state.BackColorIndex = param;
					break;
				case "fs":
					if (hasParam)
					{
						Flush();
						state.FontSizeHalfPoints = param;
					}
					break;
				case "plain":
					Flush();
					state.Bold = state.Italic = state.Underline = false;
					state.ForeColorIndex = state.BackColorIndex = -1;
					state.FontSizeHalfPoints = 0;
					state.FontIndex = -1;
					break;

				case "ql":
				case "qj":
					alignment = ALayout.Alignment.AlignNormal;
					break;
				case "qc":
					alignment = ALayout.Alignment.AlignCenter;
					break;
				case "qr":
					alignment = ALayout.Alignment.AlignOpposite;
					break;
				case "pard":
					alignment = ALayout.Alignment.AlignNormal;
					break;

				case "par":
					Flush();
					sb.Append(new Java.Lang.String("\n"));
					EndParagraph();
					break;
				case "line":
					if (state.Dest == Destination.Normal)
						pending.Append('\n');
					break;
				case "tab":
					if (state.Dest == Destination.Normal)
						pending.Append('\t');
					break;

				case "uc":
					if (hasParam)
						state.UnicodeSkip = param;
					break;
				case "u":
					if (hasParam)
					{
						int code = param < 0 ? param + 65536 : param;
						AppendChar((char)code);
						idx = SkipUnicodeFallback(idx, state.UnicodeSkip);
					}
					break;

				default:
					if (IgnoredDestinations.Contains(word))
						state.Dest = Destination.Ignore;
					break;
			}

			return idx;
		}

		// After a \uN keyword, RTF carries `count` fallback units for non-Unicode readers; skip them.
		int SkipUnicodeFallback(int idx, int count)
		{
			while (count > 0 && idx < n)
			{
				char c = rtf[idx];
				if (c == '{' || c == '}')
					break;

				if (c == '\\')
				{
					if (idx + 1 < n && rtf[idx + 1] == '\'')
					{
						idx += 4;
					}
					else
					{
						idx++;
						while (idx < n && char.IsLetter(rtf[idx]))
							idx++;
					}
				}
				else
				{
					idx++;
				}

				count--;
			}

			return idx;
		}
	}

	static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;
}
