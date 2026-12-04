/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Drawing;
using System.Windows.Forms;

namespace Klocman.Forms
{
    public sealed class CmbBasicSettings
    {
        public CmbBasicSettings(string title, string largeHeading, string smallExplanation, Icon iconSet,
            string rightButton)
            : this(title, largeHeading, smallExplanation, iconSet, null, null,
                rightButton)
        {
        }

        public CmbBasicSettings(string title, string largeHeading, string smallExplanation, Icon iconSet,
            string middleButton, string rightButton)
            : this(title, largeHeading, smallExplanation, iconSet, null, middleButton,
                rightButton)
        {
        }































        public CmbBasicSettings(string title, string largeHeading, string smallExplanation, Icon iconSet,
            string leftButton, string middleButton, string rightButton)
        {
            Title = title;
            LargeHeading = largeHeading;
            SmallExplanation = smallExplanation;
            LeftButton = leftButton;
            MiddleButton = middleButton;
            RightButton = rightButton;
            IconSet = iconSet;

            StartPosition = FormStartPosition.CenterParent;
            AlwaysOnTop = false;
        }

        public bool AlwaysOnTop { get; set; }

        public Icon IconSet { get; }
        public string LargeHeading { get; }
        public string LeftButton { get; }
        public string MiddleButton { get; }
        public string RightButton { get; }
        public string SmallExplanation { get; }

        public FormStartPosition StartPosition { get; set; }
        public string Title { get; }
        public Icon WindowIcon { get; set; }
    }
}