/*
 * TextMatchFilter - Text based filtering on ObjectListViews
 *
 * Author: Phillip Piper
 * Date: 31/05/2011 7:45am 
 *
 * Change log:
 * v2.6
 * 2012-10-13  JPP  Allow filtering to consider additional columns
 * v2.5.1
 * 2011-06-22  JPP  Handle searching for empty strings
 * v2.5.0
 * 2011-05-31  JPP  Initial version
 *
 * TO DO:
 *
 * Copyright (C) 2011-2014 Phillip Piper
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 *
 * If you wish to use this code in a closed source application, please contact phillip.piper@gmail.com.
 */

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Drawing;

namespace BrightIdeasSoftware {







    public class TextMatchFilter : AbstractModelFilter {

        #region Life and death









        public static TextMatchFilter Regex(ObjectListView olv, params string[] texts) {
            TextMatchFilter filter = new TextMatchFilter(olv);
            filter.RegexStrings = texts;
            return filter;
        }







        public static TextMatchFilter Prefix(ObjectListView olv, params string[] texts) {
            TextMatchFilter filter = new TextMatchFilter(olv);
            filter.PrefixStrings = texts;
            return filter;
        }







        public static TextMatchFilter Contains(ObjectListView olv, params string[] texts) {
            TextMatchFilter filter = new TextMatchFilter(olv);
            filter.ContainsStrings = texts;
            return filter;
        }





        public TextMatchFilter(ObjectListView olv) {
            ListView = olv;
        }






        public TextMatchFilter(ObjectListView olv, string text) {
            ListView = olv;
            ContainsStrings = new string[] { text };
        }







        public TextMatchFilter(ObjectListView olv, string text, StringComparison comparison) {
            ListView = olv;
            ContainsStrings = new string[] { text };
            StringComparison = comparison;
        }

        #endregion

        #region Public properties




        public OLVColumn[] Columns {
            get { return columns; }
            set { columns = value; }
        }
        private OLVColumn[] columns;





        public OLVColumn[] AdditionalColumns {
            get { return additionalColumns; }
            set { additionalColumns = value; }
        }
        private OLVColumn[] additionalColumns;






        public IEnumerable<string> ContainsStrings {
            get {
                foreach (TextMatchingStrategy component in MatchingStrategies)
                    yield return component.Text;
            }
            set {
                MatchingStrategies = new List<TextMatchingStrategy>();
                if (value != null) {
                    foreach (string text in value)
                        MatchingStrategies.Add(new TextContainsMatchingStrategy(this, text));
                }
            }
        }




        public bool HasComponents {
            get {
                return MatchingStrategies.Count > 0;
            }
        }








        public ObjectListView ListView {
            get { return listView; }
            set { listView = value; }
        }
        private ObjectListView listView;






        public IEnumerable<string> PrefixStrings {
            get {
                foreach (TextMatchingStrategy component in MatchingStrategies)
                    yield return component.Text;
            }
            set {
                MatchingStrategies = new List<TextMatchingStrategy>();
                if (value != null) {
                    foreach (string text in value)
                        MatchingStrategies.Add(new TextBeginsMatchingStrategy(this, text));
                }
            }
        }









        public RegexOptions RegexOptions {
            get {
                if (!regexOptions.HasValue) {
                    switch (StringComparison) {
                        case StringComparison.CurrentCulture:
                            regexOptions = RegexOptions.None;
                            break;
                        case StringComparison.CurrentCultureIgnoreCase:
                            regexOptions = RegexOptions.IgnoreCase;
                            break;
                        case StringComparison.Ordinal:
                        case StringComparison.InvariantCulture:
                            regexOptions = RegexOptions.CultureInvariant;
                            break;
                        case StringComparison.OrdinalIgnoreCase:
                        case StringComparison.InvariantCultureIgnoreCase:
                            regexOptions = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
                            break;
                        default:
                            regexOptions = RegexOptions.None;
                            break;
                    }
                }
                return regexOptions.Value;
            }
            set {
                regexOptions = value;
            }
        }
        private RegexOptions? regexOptions;






        public IEnumerable<string> RegexStrings {
            get {
                foreach (TextMatchingStrategy component in MatchingStrategies)
                    yield return component.Text;
            }
            set {
                MatchingStrategies = new List<TextMatchingStrategy>();
                if (value != null) {
                    foreach (string text in value)
                        MatchingStrategies.Add(new TextRegexMatchingStrategy(this, text));
                }
            }
        }




        public StringComparison StringComparison {
            get { return stringComparison; }
            set { stringComparison = value; }
        }
        private StringComparison stringComparison = StringComparison.InvariantCultureIgnoreCase;

        #endregion

        #region Implementation





        protected virtual IEnumerable<OLVColumn> IterateColumns() {
            if (Columns == null) {
                foreach (OLVColumn column in ListView.Columns)
                    yield return column;
            } else {
                foreach (OLVColumn column in Columns)
                    yield return column;
            }
            if (AdditionalColumns != null) {
                foreach (OLVColumn column in AdditionalColumns)
                    yield return column;
            }
        }

        #endregion

        #region Public interface






        public override bool Filter(object modelObject) {
            if (ListView == null || !HasComponents)
                return true;

            foreach (OLVColumn column in IterateColumns()) {
                if (column.IsVisible && column.Searchable) {
                    string[] cellTexts = column.GetSearchValues(modelObject);
                    if (cellTexts != null && cellTexts.Length > 0) {
                        foreach (TextMatchingStrategy filter in MatchingStrategies) {
                            if (String.IsNullOrEmpty(filter.Text))
                                return true;
                            foreach (string cellText in cellTexts) {
                                if (filter.MatchesText(cellText))
                                    return true;
                            }
                        }
                    }
                }
            }

            return false;
        }








        public IEnumerable<CharacterRange> FindAllMatchedRanges(string cellText) {
            List<CharacterRange> ranges = new List<CharacterRange>();

            foreach (TextMatchingStrategy filter in MatchingStrategies) {
                 if (!String.IsNullOrEmpty(filter.Text))
                    ranges.AddRange(filter.FindAllMatchedRanges(cellText));
            }

            return ranges;
        }






        public bool IsIncluded(OLVColumn column) {
            if (Columns == null) {
                return column.ListView == ListView;
            }

            foreach (OLVColumn x in Columns) {
                if (x == column)
                    return true;
            }

            return false;
        }

        #endregion

        #region Implementation members

        private List<TextMatchingStrategy> MatchingStrategies = new();

        #endregion

        #region Components




        abstract protected class TextMatchingStrategy {




            public StringComparison StringComparison {
                get { return TextFilter.StringComparison; }
            }




            public TextMatchFilter TextFilter {
                get { return textFilter; }
                set { textFilter = value; }
            }
            private TextMatchFilter textFilter;




            public string Text {
                get { return text; }
                set { text = value; }
            }
            private string text;













            abstract public IEnumerable<CharacterRange> FindAllMatchedRanges(string cellText);









            abstract public bool MatchesText(string cellText);
        }




        protected class TextContainsMatchingStrategy : TextMatchingStrategy {






            public TextContainsMatchingStrategy(TextMatchFilter filter, string text) {
                TextFilter = filter;
                Text = text;
            }









            override public bool MatchesText(string cellText) {
                return cellText.IndexOf(Text, StringComparison) != -1;
            }













            override public IEnumerable<CharacterRange> FindAllMatchedRanges(string cellText) {
                List<CharacterRange> ranges = new List<CharacterRange>();

                int matchIndex = cellText.IndexOf(Text, StringComparison);
                while (matchIndex != -1) {
                    ranges.Add(new CharacterRange(matchIndex, Text.Length));
                    matchIndex = cellText.IndexOf(Text, matchIndex + Text.Length, StringComparison);
                }

                return ranges;
            }
        }




        protected class TextBeginsMatchingStrategy : TextMatchingStrategy {






            public TextBeginsMatchingStrategy(TextMatchFilter filter, string text) {
                TextFilter = filter;
                Text = text;
            }









            override public bool MatchesText(string cellText) {
                return cellText.StartsWith(Text, StringComparison);
            }













            override public IEnumerable<CharacterRange> FindAllMatchedRanges(string cellText) {
                List<CharacterRange> ranges = new List<CharacterRange>();

                if (cellText.StartsWith(Text, StringComparison))
                    ranges.Add(new CharacterRange(0, Text.Length));

                return ranges;
            }

        }




        protected class TextRegexMatchingStrategy : TextMatchingStrategy {






            public TextRegexMatchingStrategy(TextMatchFilter filter, string text) {
                TextFilter = filter;
                Text = text;
            }




            public RegexOptions RegexOptions {
                get {
                    return TextFilter.RegexOptions;
                }
            }








            protected Regex Regex {
                get {
                    if (regex == null) {
                        try {
                            regex = new Regex(Text, RegexOptions);
                        }
                        catch (ArgumentException) {
                            regex = InvalidRegexMarker;
                        }
                    }
                    return regex;
                }
                set {
                    regex = value;
                }
            }
            private Regex regex;




            protected bool IsRegexInvalid {
                get {
                    return Regex == InvalidRegexMarker;
                }
            }
            static private Regex InvalidRegexMarker = new(".*");









            public override bool MatchesText(string cellText) {
                if (IsRegexInvalid)
                    return true;
                return Regex.Match(cellText).Success;
            }













            override public IEnumerable<CharacterRange> FindAllMatchedRanges(string cellText) {
                List<CharacterRange> ranges = new List<CharacterRange>();

                if (!IsRegexInvalid) {
                    foreach (Match match in Regex.Matches(cellText)) {
                        if (match.Length > 0)
                            ranges.Add(new CharacterRange(match.Index, match.Length));
                    }
                }

                return ranges;
            }
        }

        #endregion
    }
}
