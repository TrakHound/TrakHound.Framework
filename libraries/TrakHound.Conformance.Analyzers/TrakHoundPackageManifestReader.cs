// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Globalization;
using System.Text;

namespace TrakHound.Conformance.Analyzers
{
    /// <summary>
    /// What the analyzer needs from trakhound.package.json : the Package's category, its declared capabilities and its conformance exceptions
    /// </summary>
    internal sealed class TrakHoundPackageManifestInfo
    {
        public string Directory { get; set; }

        public string Category { get; set; }

        public Dictionary<string, string> Capabilities { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Exceptions { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);


        /// <summary>
        /// Reads the manifest, or returns null when it isn't valid JSON (the editor shows that error itself)
        /// </summary>
        public static TrakHoundPackageManifestInfo Read(string json, string directory)
        {
            object root;
            try
            {
                root = new JsonReader(json).ReadDocument();
            }
            catch (FormatException)
            {
                return null;
            }

            var info = new TrakHoundPackageManifestInfo { Directory = directory };
            if (root is Dictionary<string, object> obj)
            {
                info.Category = (GetIgnoreCase(obj, "category") as string)?.Trim().ToLowerInvariant();
                ReadReasons(GetIgnoreCase(obj, "capabilities"), info.Capabilities);

                if (GetIgnoreCase(obj, "conformance") is Dictionary<string, object> conformance)
                {
                    ReadReasons(GetIgnoreCase(conformance, "exceptions"), info.Exceptions);
                }
            }

            return info;
        }

        private static void ReadReasons(object value, Dictionary<string, string> target)
        {
            if (value is Dictionary<string, object> reasons)
            {
                foreach (var reason in reasons)
                {
                    // A declaration without a reason doesn't count (th pack refuses it), so the rule is reported as if it weren't there
                    if (reason.Value is string text && !string.IsNullOrWhiteSpace(text)) target[reason.Key] = text.Trim();
                }
            }
        }

        private static object GetIgnoreCase(Dictionary<string, object> obj, string key)
        {
            if (obj.TryGetValue(key, out var value)) return value;
            foreach (var pair in obj)
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            }
            return null;
        }


        /// <summary>
        /// A small JSON reader (objects, arrays, strings, numbers and literals), since an analyzer can't bring System.Text.Json with it
        /// </summary>
        private sealed class JsonReader
        {
            private readonly string _text;
            private int _position;

            public JsonReader(string text) => _text = text ?? "";

            public object ReadDocument()
            {
                SkipWhitespace();
                var value = ReadValue();
                SkipWhitespace();
                if (_position != _text.Length) throw new FormatException("Unexpected text after the JSON value");
                return value;
            }

            private object ReadValue()
            {
                SkipWhitespace();
                if (_position >= _text.Length) throw new FormatException("Unexpected end of JSON");

                switch (_text[_position])
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': ReadLiteral("true"); return true;
                    case 'f': ReadLiteral("false"); return false;
                    case 'n': ReadLiteral("null"); return null;
                    default: return ReadNumber();
                }
            }

            private Dictionary<string, object> ReadObject()
            {
                var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                _position++;
                SkipWhitespace();
                if (Peek() == '}') { _position++; return obj; }

                while (true)
                {
                    SkipWhitespace();
                    if (Peek() != '"') throw new FormatException("Expected a property name");
                    var key = ReadString();
                    SkipWhitespace();
                    Expect(':');
                    obj[key] = ReadValue();
                    SkipWhitespace();

                    var c = Next();
                    if (c == '}') return obj;
                    if (c != ',') throw new FormatException("Expected ',' or '}'");
                }
            }

            private List<object> ReadArray()
            {
                var array = new List<object>();
                _position++;
                SkipWhitespace();
                if (Peek() == ']') { _position++; return array; }

                while (true)
                {
                    array.Add(ReadValue());
                    SkipWhitespace();

                    var c = Next();
                    if (c == ']') return array;
                    if (c != ',') throw new FormatException("Expected ',' or ']'");
                }
            }

            private string ReadString()
            {
                Expect('"');
                var builder = new StringBuilder();
                while (true)
                {
                    var c = Next();
                    if (c == '"') return builder.ToString();
                    if (c != '\\') { builder.Append(c); continue; }

                    var escape = Next();
                    switch (escape)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (_position + 4 > _text.Length) throw new FormatException("Incomplete \\u escape");
                            builder.Append((char)int.Parse(_text.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _position += 4;
                            break;
                        default: throw new FormatException("Unknown escape");
                    }
                }
            }

            private object ReadNumber()
            {
                var start = _position;
                while (_position < _text.Length && "+-0123456789.eE".IndexOf(_text[_position]) >= 0) _position++;
                if (start == _position) throw new FormatException("Unexpected character");
                return double.Parse(_text.Substring(start, _position - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            private void ReadLiteral(string literal)
            {
                if (string.CompareOrdinal(_text, _position, literal, 0, literal.Length) != 0) throw new FormatException("Unexpected literal");
                _position += literal.Length;
            }

            private void Expect(char c)
            {
                if (Next() != c) throw new FormatException($"Expected '{c}'");
            }

            private char Peek() => _position < _text.Length ? _text[_position] : '\0';

            private char Next()
            {
                if (_position >= _text.Length) throw new FormatException("Unexpected end of JSON");
                return _text[_position++];
            }

            private void SkipWhitespace()
            {
                // A BOM can lead the file (the templates are saved with one)
                while (_position < _text.Length && (char.IsWhiteSpace(_text[_position]) || _text[_position] == '﻿')) _position++;
            }
        }
    }
}
