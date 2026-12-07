// --------------------------------------------------------------------------------------------------------------------
// <copyright file="BrregExternalSearchProviderUtil.cs" company="Clued In">
//   Copyright (c) 2019 Clued In. All rights reserved.
// </copyright>
// <summary>
//   Implements the brreg external search provider utility class.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using CluedIn.Core;
using CluedIn.Processing.EntityResolution;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CluedIn.ExternalSearch.Providers.Bregg
{
    public static class BrregExternalSearchProviderUtil
    {
        public static bool IsJson(string jsonString)
        {
            try
            {
                if (!string.IsNullOrEmpty(jsonString))
                {
                    var obj = JToken.Parse(jsonString);
                    return true;
                }
            }
            catch (JsonReaderException)
            {
                return false;
            }

            return false;
        }

        internal static bool CanDeserializeTo<T>(string jsonString)
        {
            try
            {
                if (!string.IsNullOrEmpty(jsonString))
                {
                    var obj = JsonConvert.DeserializeObject<T>(jsonString);
                    return true;
                }
            }
            catch (JsonSerializationException)
            {
                return false;
            }

            return false;
        }

        /// <summary>
        /// Formats a Brreg historical name period, e.g. "2001-05-11 08:32:09" / "2007-10-01 06:44:33" => "2001-05-11 to 2007-10-01".
        /// Returns null when neither date is available.
        /// </summary>
        internal static string FormatHistoricalNameDate(string fromDate, string toDate)
        {
            var from = ToDateOnly(fromDate);
            var to   = ToDateOnly(toDate);

            if (from != null && to != null) return $"{from} to {to}";
            if (from != null)               return $"from {from}";
            if (to != null)                 return $"until {to}";

            return null;
        }

        private static string ToDateOnly(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            value = value.Trim();

            // Brreg returns "yyyy-MM-dd HH:mm:ss"; only the date part is relevant.
            return value.Length > 10 ? value.Substring(0, 10) : value;
        }

        internal static Func<string, bool> NamePostFixFilter(HashSet<string> countryCode, Func<string, bool> countryFilter, HashSet<string> contains, HashSet<string> name, HashSet<string> postFixes)
        {
            bool PostFixFilter(string value)
            {
                if (countryCode != null && countryCode.Any() && !countryCode.Any(countryFilter)) return true;

                value = value.ToLowerInvariant();

                if (contains.Any(c => value.Contains(c))) return false;

                var nameFix = OrganizationName.Parse(value);
                {
                    if (name == null || string.IsNullOrEmpty(nameFix.Postfix)) return true;

                    if (postFixes.Contains(nameFix.Postfix.ToLowerInvariant())) return false;
                }

                if (postFixes.Any(v => value.EndsWith(v))) return false;

                return true;
            }

            return PostFixFilter;
        }
    }
}
