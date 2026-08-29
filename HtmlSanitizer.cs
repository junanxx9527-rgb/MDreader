using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MDreader
{
    public static class HtmlSanitizer
    {
        private static readonly HashSet<string> AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a", "abbr", "address", "article", "aside", "audio", "b", "bdi", "bdo", "big",
            "blockquote", "br", "caption", "center", "cite", "code", "col", "colgroup", "data",
            "dd", "del", "details", "dfn", "div", "dl", "dt", "em", "fieldset", "figcaption",
            "figure", "footer", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup", "hr",
            "i", "iframe", "img", "ins", "kbd", "label", "legend", "li", "main", "mark", "meter",
            "nav", "ol", "p", "picture", "pre", "progress", "q", "rp", "rt", "ruby", "s", "samp",
            "section", "small", "source", "span", "strike", "strong", "sub", "summary", "sup",
            "table", "tbody", "td", "tfoot", "th", "thead", "time", "tr", "track", "u", "ul",
            "var", "video", "wbr",

            // Presentational SVG. Active SVG features such as script, foreignObject and animation
            // are intentionally absent.
            "svg", "g", "path", "circle", "ellipse", "line", "polyline", "polygon", "rect",
            "text", "tspan", "defs", "lineargradient", "radialgradient", "stop", "clippath",
            "mask", "pattern", "use", "symbol", "title", "desc", "marker",

            // MathML elements handled by MathJax's MathML input component.
            "math", "maction", "maligngroup", "malignmark", "menclose", "merror", "mfenced",
            "mfrac", "mglyph", "mi", "mlabeledtr", "mlongdiv", "mmultiscripts", "mn", "mo",
            "mover", "mpadded", "mphantom", "mroot", "mrow", "ms", "mspace", "msqrt",
            "mstyle", "msub", "msubsup", "msup", "mtable", "mtd", "mtext", "mtr", "munder",
            "munderover", "semantics"
        };

        private static readonly HashSet<string> VoidTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "br", "col", "hr", "img", "source", "track", "wbr"
        };

        private static readonly HashSet<string> BooleanAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "allowfullscreen", "autoplay", "checked", "controls", "default", "disabled", "hidden",
            "loop", "multiple", "muted", "open", "playsinline", "readonly", "required", "reversed",
            "selected"
        };

        private static readonly HashSet<string> AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "abbr", "alt", "aria-label", "aria-hidden", "allow", "allowfullscreen", "autoplay",
            "axis", "border", "cellpadding", "cellspacing", "checked", "cite", "class", "colspan",
            "controls", "coords", "datetime", "default", "dir", "disabled", "download", "headers",
            "height", "hidden", "href", "hreflang", "id", "kind", "label", "lang", "loading", "loop",
            "max", "media", "min", "muted", "open", "playsinline", "poster", "preload",
            "referrerpolicy", "rel", "reversed", "role", "rowspan", "scope", "shape", "span", "src",
            "srclang", "start", "style", "tabindex", "target", "title", "type", "value", "width",
            "wrap",

            // SVG presentation and geometry.
            "alignment-baseline", "clip-path", "clip-rule", "cx", "cy", "d", "dominant-baseline",
            "fill", "fill-opacity", "fill-rule", "font-family", "font-size", "font-style",
            "font-weight", "fx", "fy", "gradienttransform", "gradientunits", "marker-end",
            "marker-mid", "marker-start", "mask", "offset", "opacity", "orient", "points",
            "preserveaspectratio", "r", "refx", "refy", "rx", "ry", "spreadmethod", "stop-color",
            "stop-opacity", "stroke", "stroke-dasharray", "stroke-dashoffset", "stroke-linecap",
            "stroke-linejoin", "stroke-miterlimit", "stroke-opacity", "stroke-width", "text-anchor",
            "transform", "viewbox", "x", "x1", "x2", "xlink:href", "y", "y1", "y2",

            // MathML presentation.
            "accent", "accentunder", "columnalign", "columnlines", "columnspacing", "displaystyle",
            "fence", "form", "frame", "lspace", "mathbackground", "mathcolor", "mathsize",
            "mathvariant", "maxsize", "minsize", "movablelimits", "notation", "rowalign",
            "rowlines", "rowspacing", "rspace", "scriptlevel", "separator", "stretchy",
            "symmetric", "voffset"
        };

        private static readonly Regex DangerousContainer = new Regex(
            @"<\s*(script|style|object|embed|form|template|noscript|portal)\b[^>]*>.*?<\s*/\s*\1\s*>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex DangerousSingleTag = new Regex(
            @"<\s*/?\s*(script|style|object|embed|form|template|noscript|portal|base|link|meta)\b[^>]*>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex HtmlToken = new Regex(
            @"<!--.*?-->|<![^>]*>|<\s*/?\s*[A-Za-z][^>]*>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex Tag = new Regex(
            @"^<\s*(?<close>/)?\s*(?<name>[A-Za-z][A-Za-z0-9:-]*)(?<attrs>[^>]*)>$",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex Attribute = new Regex(
            @"(?<name>[A-Za-z_:][A-Za-z0-9_.:-]*)(?:\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<bare>[^\s""'=<>`]+)))?",
            RegexOptions.Singleline | RegexOptions.Compiled);

        public static string SanitizeFragment(string html)
        {
            if (string.IsNullOrEmpty(html)) return string.Empty;

            string cleaned = DangerousContainer.Replace(html, string.Empty);
            cleaned = DangerousSingleTag.Replace(cleaned, string.Empty);
            var output = new StringBuilder(cleaned.Length);
            int offset = 0;
            foreach (Match token in HtmlToken.Matches(cleaned))
            {
                if (token.Index > offset) output.Append(cleaned, offset, token.Index - offset);
                output.Append(SanitizeTag(token.Value));
                offset = token.Index + token.Length;
            }
            if (offset < cleaned.Length) output.Append(cleaned, offset, cleaned.Length - offset);
            return output.ToString();
        }

        public static bool IsSafeUri(string value, bool allowDataImage)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string decoded = WebUtility.HtmlDecode(value).Trim();
            if (decoded.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0) return false;
            if (decoded.StartsWith("#", StringComparison.Ordinal)) return true;
            if (allowDataImage && Regex.IsMatch(decoded, @"^data:image/(png|gif|jpe?g|webp|bmp);base64,", RegexOptions.IgnoreCase)) return true;

            Uri absolute;
            if (Uri.TryCreate(decoded, UriKind.Absolute, out absolute))
            {
                return absolute.Scheme == Uri.UriSchemeHttp ||
                    absolute.Scheme == Uri.UriSchemeHttps ||
                    absolute.Scheme == Uri.UriSchemeFile ||
                    absolute.Scheme == Uri.UriSchemeMailto ||
                    absolute.Scheme == "tel" ||
                    absolute.Scheme == "obsidian";
            }

            Uri relative;
            return Uri.TryCreate(decoded, UriKind.Relative, out relative) &&
                !decoded.StartsWith("//", StringComparison.Ordinal);
        }

        private static string SanitizeTag(string source)
        {
            if (source.StartsWith("<!--", StringComparison.Ordinal)) return source;
            Match tag = Tag.Match(source);
            if (!tag.Success) return Escape(source);

            string name = tag.Groups["name"].Value.ToLowerInvariant();
            if (!AllowedTags.Contains(name)) return Escape(source);
            bool closing = tag.Groups["close"].Success;
            if (closing) return VoidTags.Contains(name) ? string.Empty : "</" + name + ">";

            var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var booleanAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Attribute.Matches(tag.Groups["attrs"].Value))
            {
                string attributeName = match.Groups["name"].Value.ToLowerInvariant();
                if (attributeName == name || attributeName.StartsWith("on", StringComparison.OrdinalIgnoreCase)) continue;
                if (attributeName == "srcdoc" || attributeName == "sandbox") continue;
                if (!IsAllowedAttribute(attributeName)) continue;

                string value = match.Groups["dq"].Success ? match.Groups["dq"].Value :
                    match.Groups["sq"].Success ? match.Groups["sq"].Value :
                    match.Groups["bare"].Success ? match.Groups["bare"].Value : null;

                if (value == null)
                {
                    if (BooleanAttributes.Contains(attributeName)) booleanAttributes.Add(attributeName);
                    continue;
                }

                value = WebUtility.HtmlDecode(value);
                if ((attributeName == "href" || attributeName == "xlink:href") && !IsSafeUri(value, false)) continue;
                if ((attributeName == "src" || attributeName == "poster") && !IsSafeResourceUri(value, name == "img")) continue;
                if (attributeName == "style")
                {
                    value = SanitizeStyle(value);
                    if (value.Length == 0) continue;
                }
                if (attributeName == "target" && value != "_blank" && value != "_self") continue;
                attributes[attributeName] = value;
            }

            if (name == "iframe")
            {
                attributes["sandbox"] = "allow-scripts allow-forms allow-popups allow-popups-to-escape-sandbox allow-presentation";
                attributes["loading"] = "lazy";
                attributes["referrerpolicy"] = "no-referrer";
                attributes["allow"] = "autoplay; encrypted-media; picture-in-picture; fullscreen";
                booleanAttributes.Add("allowfullscreen");
            }
            else if (name == "audio" || name == "video")
            {
                booleanAttributes.Add("controls");
            }
            else if (name == "a" && attributes.ContainsKey("target") && attributes["target"] == "_blank")
            {
                attributes["rel"] = "noopener noreferrer";
            }

            var output = new StringBuilder();
            output.Append("<").Append(name);
            foreach (KeyValuePair<string, string> item in attributes)
            {
                output.Append(" ").Append(item.Key).Append("=\"").Append(EscapeAttribute(item.Value)).Append("\"");
            }
            foreach (string item in booleanAttributes)
            {
                if (!attributes.ContainsKey(item)) output.Append(" ").Append(item);
            }
            if (VoidTags.Contains(name) || source.TrimEnd().EndsWith("/>", StringComparison.Ordinal)) output.Append(">");
            else output.Append(">");
            return output.ToString();
        }

        private static bool IsAllowedAttribute(string name)
        {
            return AllowedAttributes.Contains(name) ||
                name.StartsWith("data-", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("aria-", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSafeResourceUri(string value, bool allowDataImage)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string decoded = WebUtility.HtmlDecode(value).Trim();
            if (decoded.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0) return false;
            if (allowDataImage && Regex.IsMatch(decoded, @"^data:image/(png|gif|jpe?g|webp|bmp);base64,", RegexOptions.IgnoreCase)) return true;

            Uri absolute;
            if (Uri.TryCreate(decoded, UriKind.Absolute, out absolute))
            {
                return absolute.Scheme == Uri.UriSchemeHttp ||
                    absolute.Scheme == Uri.UriSchemeHttps ||
                    absolute.Scheme == Uri.UriSchemeFile;
            }

            Uri relative;
            return Uri.TryCreate(decoded, UriKind.Relative, out relative) &&
                !decoded.StartsWith("//", StringComparison.Ordinal);
        }

        private static string SanitizeStyle(string style)
        {
            if (string.IsNullOrWhiteSpace(style)) return string.Empty;
            string decoded = WebUtility.HtmlDecode(style);
            if (Regex.IsMatch(decoded, @"url\s*\(|expression\s*\(|javascript\s*:|@import|behavior\s*:|-moz-binding", RegexOptions.IgnoreCase)) return string.Empty;

            var result = new StringBuilder();
            string[] declarations = decoded.Split(';');
            foreach (string declaration in declarations)
            {
                int colon = declaration.IndexOf(':');
                if (colon <= 0) continue;
                string property = declaration.Substring(0, colon).Trim().ToLowerInvariant();
                string value = declaration.Substring(colon + 1).Trim();
                if (!Regex.IsMatch(property, @"^(--[a-z0-9_-]+|[a-z][a-z0-9-]*)$", RegexOptions.IgnoreCase)) continue;
                if (value.Length == 0 || value.IndexOfAny(new[] { '<', '>', '{', '}' }) >= 0) continue;
                if (result.Length > 0) result.Append(";");
                result.Append(property).Append(":").Append(value);
            }
            return result.ToString();
        }

        private static string Escape(string value)
        {
            return (value ?? string.Empty)
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;");
        }

        private static string EscapeAttribute(string value)
        {
            return Escape(value).Replace("'", "&#39;");
        }
    }
}
