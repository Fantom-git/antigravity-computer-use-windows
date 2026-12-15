using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace ComputerUse
{
    internal static class JsonHelper
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            ser.RecursionLimit = 100;
            return ser;
        }

        public static string Serialize(object obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static Dictionary<string, object> DeserializeDict(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return new Dictionary<string, object>();
            }
            object parsed = CreateSerializer().DeserializeObject(json);
            Dictionary<string, object> dict = parsed as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ArgumentException("Expected JSON object.");
            }
            return dict;
        }

        public static string GetString(Dictionary<string, object> dict, string key, string defaultValue)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
            {
                return defaultValue;
            }
            return Convert.ToString(dict[key], CultureInfo.InvariantCulture);
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool defaultValue)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
            {
                return defaultValue;
            }
            object val = dict[key];
            if (val is bool)
            {
                return (bool)val;
            }
            string s = Convert.ToString(val, CultureInfo.InvariantCulture).Trim();
            bool parsed;
            if (bool.TryParse(s, out parsed))
            {
                return parsed;
            }
            if (s == "1") return true;
            if (s == "0") return false;
            return defaultValue;
        }

        public static int GetInt(Dictionary<string, object> dict, string key, int defaultValue)
        {
            int? nullable = GetNullableInt(dict, key);
            return nullable.HasValue ? nullable.Value : defaultValue;
        }

        public static int? GetNullableInt(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
            {
                return null;
            }
            object val = dict[key];
            if (val is int) return (int)val;
            if (val is long) return (int)(long)val;
            if (val is double) return (int)Math.Round((double)val);
            if (val is decimal) return (int)Math.Round((decimal)val);
            int parsed;
            if (int.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return null;
        }

        public static long? GetNullableLong(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
            {
                return null;
            }
            object val = dict[key];
            if (val is long) return (long)val;
            if (val is int) return (long)(int)val;
            if (val is double) return (long)Math.Round((double)val);
            if (val is decimal) return (long)Math.Round((decimal)val);
            string s = Convert.ToString(val, CultureInfo.InvariantCulture).Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                long hexVal;
                if (long.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hexVal))
                {
                    return hexVal;
                }
            }
            long parsed;
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return null;
        }

        public static double GetDouble(Dictionary<string, object> dict, string key, double defaultValue)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
            {
                return defaultValue;
            }
            object val = dict[key];
            if (val is double) return (double)val;
            if (val is int) return (double)(int)val;
            if (val is long) return (double)(long)val;
            if (val is decimal) return (double)(decimal)val;
            double parsed;
            if (double.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return defaultValue;
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
            {
                return null;
            }
            return dict[key] as Dictionary<string, object>;
        }

        public static List<string> GetStringList(Dictionary<string, object> dict, string key)
        {
            List<string> result = new List<string>();
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
            {
                return result;
            }
            IEnumerable seq = dict[key] as IEnumerable;
            if (seq == null || dict[key] is string)
            {
                string single = dict[key] as string;
                if (!string.IsNullOrEmpty(single))
                {
                    result.Add(single);
                }
                return result;
            }
            foreach (object item in seq)
            {
                if (item != null)
                {
                    string s = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(s))
                    {
                        result.Add(s);
                    }
                }
            }
            return result;
        }
    }
}
