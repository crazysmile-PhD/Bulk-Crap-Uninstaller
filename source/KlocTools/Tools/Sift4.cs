using System;

namespace Klocman.Tools;

internal static class Sift4
{
    public static int SimplestDistance(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, int maxOffset)
    {
        var l1 = s1.Length;
        var l2 = s2.Length;

        if (l1 == 0) return l2;
        if (l2 == 0) return l1;

        var c1 = 0;
        var c2 = 0;
        var lcss = 0;
        var localCs = 0;

        while ((c1 < l1) && (c2 < l2))
        {
            if (s1[c1] == s2[c2])
            {
                localCs++;
            }
            else
            {
                lcss += localCs;
                localCs = 0;
                if (c1 != c2)
                {
                    c1 = c2 = Math.Max(c1, c2);
                }

                for (var i = 0; i < maxOffset && (c1 + i < l1 && c2 + i < l2); i++)
                {
                    if (s1[c1 + i] == s2[c2])
                    {
                        c1 += i - 1;
                        c2--;
                        break;
                    }
                    if (s1[c1] == s2[c2 + i])
                    {
                        c1--;
                        c2 += i - 1;
                        break;
                    }
                }
            }
            c1++;
            c2++;
        }
        lcss += localCs;
        return Math.Max(l1, l2) - lcss;
    }
}
