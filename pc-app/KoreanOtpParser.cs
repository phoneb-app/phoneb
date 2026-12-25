using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace PhoneB
{
    internal sealed class OtpResult
    {
        public string code;
        public string source_app;
        public string sender;
        public string preview_text;
        public int expires_in_sec;
        public double confidence;
    }

    internal static class KoreanOtpParser
    {
        private static readonly Regex StrongKeywords = new Regex(
            @"(인증\s*번호|확인\s*코드|인증\s*코드|보안\s*코드|일회용\s*(비밀번호|코드|인증)|본인\s*확인|본인\s*인증|문자\s*인증|휴대폰\s*인증|이메일\s*인증|로그인\s*코드|안전\s*인증|OTP|verification\s*code|security\s*code|passcode|one[- ]?time\s*(code|password|pin)|auth(entication)?\s*code|2FA|two[- ]?factor|login\s*code)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ApprovalKeyword = new Regex(
            @"(승인\s*번호)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PaymentNoise = new Regex(
            @"(결제\s*완료|카드\s*승인|일시불|할부|누적\s*금액|잔액|입금|출금|이체\s*완료|송금\s*완료|배송\s*완료|운송장|송장\s*번호|주문\s*번호|예약\s*번호|택배)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SupportKeywords = new Regex(
            @"(\[Web발신\]|입력\s*해|입력\s*하|타인|노출|유출|유효\s*시간|발급|로그인|본인이\s*요청|enter\s*(this\s*)?code|do\s*not\s*share)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ExpiryMinRegex = new Regex(
            @"(\d{1,2})\s*분\s*(이내|동안|간|후\s*만료|유효)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Negative masks: replaced with spaces of identical length to preserve indices!
        private static readonly Regex[] NegativeMasks = new Regex[]
        {
            // URLs
            new Regex(@"https?://\S+", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            // Phone & customer service numbers (010-1234-5678, 02-123-4567, 1588-1234, +82-10-...)
            new Regex(@"(?:\+82[-\s]?|0)(?:1[016789]|2|[3-6]\d|70)[-\s]?\d{3,4}[-\s]?\d{4}", RegexOptions.Compiled),
            new Regex(@"\b(?:15\d{2}|16\d{2}|18\d{2})[-\s]?\d{4}\b", RegexOptions.Compiled),
            // Money / Currency (50,000원, 12000원, KRW 50,000, $120.00, 3,500P, 10,000캐시)
            new Regex(@"\d{1,3}(?:,\d{3})+(?:\.\d+)?\s*(?:원|KRW|포인트|P|캐시|점|명|건|개)?", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            new Regex(@"\d+\s*(?:원|만원|천원|KRW|USD|달러|엔|유로|%|프로|퍼센트|MB|GB|KB|km|kg|시간|분|초|일|개월|년|회|차|층|호|동|번지|명|건|개)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            new Regex(@"(?:KRW|USD|￦|\$)\s*\d[\d,\.]*", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            // Dates (2026-12-25, 2026.12.25, 2026/12/25, 12/25, 12.25, 12월 25일)
            new Regex(@"(?:19|20)\d{2}[-./]\d{1,2}[-./]\d{1,2}", RegexOptions.Compiled),
            new Regex(@"\b\d{1,2}[-./]\d{1,2}\b", RegexOptions.Compiled),
            // Times (15:30, 15:30:22)
            new Regex(@"\b\d{1,2}:\d{2}(?::\d{2})?\b", RegexOptions.Compiled),
            // Card last-4 digits: 신한(1234), 국민카드(5678), 카드 1234, 끝자리 1234, ****-1234, 1234*5678
            new Regex(@"[가-힣A-Za-z]+카드\s*\(?\d{4}\)?", RegexOptions.Compiled),
            new Regex(@"[가-힣]{2,6}\(\d{4}\)", RegexOptions.Compiled),
            new Regex(@"(?:끝자리|카드번호|계좌번호?|계좌|운송장|송장번호?|주문번호?|예약번호?|회원번호?|사업자번호?)\s*[:：]?\s*[\d\-\*]{4,24}", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            new Regex(@"\*{2,}[-\s]?\d{4}", RegexOptions.Compiled),
            // Account / tracking / business reg numbers with dashes (110-123-456789, 123-45-67890)
            new Regex(@"\b\d{3,4}-\d{2,4}-\d{4,8}\b", RegexOptions.Compiled),
            // Any pure digit sequence of 9 or more digits (account / order / tracking / timestamp)
            new Regex(@"(?<!\d)\d{9,}(?!\d)", RegexOptions.Compiled)
        };

        // Candidate matchers:
        // 1) Prefix + 6 digits like G-482910 or A-123456
        private static readonly Regex PrefixedOtpRegex = new Regex(
            @"(?<![A-Za-z0-9])[A-Z]-(\d{4,8})(?!\d)",
            RegexOptions.Compiled);

        // 2) Split 3+3 digits like "482 910" or "482-910" (only accepted near strong keyword)
        private static readonly Regex SplitSixRegex = new Regex(
            @"(?<!\d)(\d{3})[-\s](\d{3})(?!\d)",
            RegexOptions.Compiled);

        // 3) Standard 4..8 digit numbers
        private static readonly Regex DigitsRegex = new Regex(
            @"(?<!\d)(\d{4,8})(?!\d)",
            RegexOptions.Compiled);

        private static readonly HashSet<string> AuthAppHints = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "com.sktelecom.tauth", "com.kt.ktauth", "com.lguplus.smartotp",
            "viva.republica.toss", "com.google.android.apps.authenticator2",
            "com.azure.authenticator", "com.authy.authy", "com.nhn.android.search",
            "PASS", "토스", "네이버", "Google", "SMS"
        };

        private sealed class Candidate
        {
            public string Code;
            public int Index;
            public int EndIndex;
            public bool IsSplit;
            public bool IsPrefixed;
        }

        public static string StripInvisibleFormatChars(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '\uFFFC' || c == '\uFFFD' || c == '\uFE0E' || c == '\uFE0F') continue;
                System.Globalization.UnicodeCategory cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == System.Globalization.UnicodeCategory.Format) continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        public static OtpResult Parse(string text, string sourceApp, string sender)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;

            string normalized = StripInvisibleFormatChars(text).Replace('\u3000', ' ').Replace("\r\n", "\n").Replace('\r', '\n');

            // Collect strong keyword spans
            List<int[]> keywordSpans = new List<int[]>();
            foreach (Match km in StrongKeywords.Matches(normalized))
            {
                keywordSpans.Add(new int[] { km.Index, km.Index + km.Length });
            }

            bool hasPaymentNoise = PaymentNoise.IsMatch(normalized);
            bool hasStrong = keywordSpans.Count > 0;

            // "승인번호" counts as strong ONLY if NOT a card payment/delivery notification
            if (!hasStrong && !hasPaymentNoise)
            {
                foreach (Match am in ApprovalKeyword.Matches(normalized))
                {
                    keywordSpans.Add(new int[] { am.Index, am.Index + am.Length });
                    hasStrong = true;
                }
            }

            bool hasSupport = SupportKeywords.IsMatch(normalized);
            bool isAuthApp = (!string.IsNullOrEmpty(sourceApp) && AuthAppHints.Contains(sourceApp))
                || (!string.IsNullOrEmpty(sender) && (sender.IndexOf("PASS", StringComparison.OrdinalIgnoreCase) >= 0
                    || sender.IndexOf("인증", StringComparison.OrdinalIgnoreCase) >= 0));

            // Require at least a strong keyword, or auth app + support keyword
            if (!hasStrong && !(isAuthApp && hasSupport))
            {
                return null;
            }

            // Build masked string preserving exact character positions
            char[] maskedChars = normalized.ToCharArray();
            for (int r = 0; r < NegativeMasks.Length; r++)
            {
                foreach (Match nm in NegativeMasks[r].Matches(normalized))
                {
                    for (int i = nm.Index; i < nm.Index + nm.Length && i < maskedChars.Length; i++)
                    {
                        maskedChars[i] = ' ';
                    }
                }
            }
            string masked = new string(maskedChars);

            List<Candidate> candidates = new List<Candidate>();
            HashSet<string> seenPos = new HashSet<string>();

            foreach (Match m in PrefixedOtpRegex.Matches(masked))
            {
                Group g = m.Groups[1];
                string key = g.Index + ":" + g.Length;
                if (seenPos.Add(key))
                {
                    candidates.Add(new Candidate
                    {
                        Code = g.Value,
                        Index = m.Index,
                        EndIndex = m.Index + m.Length,
                        IsPrefixed = true
                    });
                }
            }

            foreach (Match m in DigitsRegex.Matches(masked))
            {
                Group g = m.Groups[1];
                string key = g.Index + ":" + g.Length;
                if (seenPos.Add(key))
                {
                    candidates.Add(new Candidate
                    {
                        Code = g.Value,
                        Index = g.Index,
                        EndIndex = g.Index + g.Length
                    });
                }
            }

            if (hasStrong)
            {
                foreach (Match m in SplitSixRegex.Matches(masked))
                {
                    string joined = m.Groups[1].Value + m.Groups[2].Value;
                    candidates.Add(new Candidate
                    {
                        Code = joined,
                        Index = m.Index,
                        EndIndex = m.Index + m.Length,
                        IsSplit = true
                    });
                }
            }

            if (candidates.Count == 0) return null;

            Candidate best = null;
            double bestScore = 0.0;

            foreach (Candidate c in candidates)
            {
                // Reject obvious calendar years (e.g. 2024..2035) unless bracketed or prefixed or immediately next to keyword
                bool looksLikeYear = c.Code.Length == 4 && (c.Code.StartsWith("19") || c.Code.StartsWith("20"));
                int minDist = ComputeMinDistance(c.Index, c.EndIndex, keywordSpans);

                if (looksLikeYear && !c.IsPrefixed && minDist > 12) continue;

                double score = 0.0;
                if (hasStrong) score += 0.55;
                else if (isAuthApp && hasSupport) score += 0.45;

                if (hasSupport) score += 0.12;

                // Code length preference (6-digit most common in KR, 4-8 valid)
                if (c.Code.Length == 6) score += 0.15;
                else if (c.Code.Length == 4 || c.Code.Length == 5) score += 0.06;
                else if (c.Code.Length == 7 || c.Code.Length == 8) score += 0.08;

                if (c.IsPrefixed) score += 0.15;
                if (c.IsSplit)
                {
                    if (minDist > 25) continue;
                    score += 0.05;
                }

                // Bracket / colon / quote framing bonus: [482910], (482910), : 482910
                if (HasBracketOrColonFraming(normalized, c.Index, c.EndIndex))
                {
                    score += 0.12;
                }

                // Proximity to nearest strong keyword
                if (keywordSpans.Count > 0)
                {
                    if (minDist <= 8) score += 0.25;
                    else if (minDist <= 22) score += 0.20;
                    else if (minDist <= 45) score += 0.12;
                    else if (minDist <= 85) score += 0.04;
                    else score -= 0.20;
                }

                // Slight preference when candidate appears AFTER the keyword ("인증번호: 482910")
                if (AppearsRightAfterKeyword(c.Index, keywordSpans))
                {
                    score += 0.08;
                }

                // Penalize if payment noise exists and candidate is far from OTP keyword
                if (hasPaymentNoise && minDist > 25)
                {
                    score -= 0.30;
                }

                if (score > 1.0) score = 1.0;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            if (best == null || bestScore < 0.70) return null;

            int expiresSec = 180;
            Match em = ExpiryMinRegex.Match(normalized);
            if (em.Success)
            {
                int mins;
                if (int.TryParse(em.Groups[1].Value, out mins) && mins >= 1 && mins <= 30)
                {
                    expiresSec = mins * 60;
                }
            }

            string preview = normalized.Replace('\n', ' ').Trim();
            if (preview.Length > 120) preview = preview.Substring(0, 117) + "...";

            return new OtpResult
            {
                code = best.Code,
                source_app = string.IsNullOrEmpty(sourceApp) ? "SMS" : sourceApp,
                sender = string.IsNullOrEmpty(sender) ? "" : sender,
                preview_text = preview,
                expires_in_sec = expiresSec,
                confidence = Math.Round(bestScore, 2)
            };
        }

        private static int ComputeMinDistance(int start, int end, List<int[]> spans)
        {
            if (spans.Count == 0) return 999;
            int best = int.MaxValue;
            for (int i = 0; i < spans.Count; i++)
            {
                int ks = spans[i][0];
                int ke = spans[i][1];
                int d;
                if (end <= ks) d = ks - end;
                else if (start >= ke) d = start - ke;
                else d = 0;
                if (d < best) best = d;
            }
            return best;
        }

        private static bool AppearsRightAfterKeyword(int start, List<int[]> spans)
        {
            for (int i = 0; i < spans.Count; i++)
            {
                int ke = spans[i][1];
                if (start >= ke && (start - ke) <= 22) return true;
            }
            return false;
        }

        private static bool HasBracketOrColonFraming(string text, int start, int end)
        {
            if (start > 0 && end < text.Length)
            {
                char before = text[start - 1];
                char after = text[end];
                if ((before == '[' && after == ']') || (before == '(' && after == ')')
                    || (before == '<' && after == '>') || (before == '"' && after == '"')
                    || (before == '\'' && after == '\''))
                {
                    return true;
                }
            }
            int lookback = Math.Max(0, start - 4);
            for (int i = start - 1; i >= lookback; i--)
            {
                char c = text[i];
                if (c == ':' || c == '：') return true;
                if (!char.IsWhiteSpace(c)) break;
            }
            return false;
        }
    }
}
