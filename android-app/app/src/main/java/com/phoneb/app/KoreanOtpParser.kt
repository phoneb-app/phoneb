package com.phoneb.app

import kotlin.math.min
import kotlin.math.round

data class OtpMatch(
    val code: String,
    val sourceApp: String,
    val sender: String,
    val previewText: String,
    val expiresInSec: Int,
    val confidence: Double
)

object KoreanOtpParser {
    private val strongKeywords = Regex(
        """(인증\s*번호|확인\s*코드|인증\s*코드|보안\s*코드|일회용\s*(비밀번호|코드|인증)|본인\s*확인|본인\s*인증|문자\s*인증|휴대폰\s*인증|이메일\s*인증|로그인\s*코드|안전\s*인증|OTP|verification\s*code|security\s*code|passcode|one[- ]?time\s*(code|password|pin)|auth(entication)?\s*code|2FA|two[- ]?factor|login\s*code)""",
        RegexOption.IGNORE_CASE
    )

    private val approvalKeyword = Regex("""(승인\s*번호)""", RegexOption.IGNORE_CASE)

    private val paymentNoise = Regex(
        """(결제\s*완료|카드\s*승인|일시불|할부|누적\s*금액|잔액|입금|출금|이체\s*완료|송금\s*완료|배송\s*완료|운송장|송장\s*번호|주문\s*번호|예약\s*번호|택배)""",
        RegexOption.IGNORE_CASE
    )

    private val supportKeywords = Regex(
        """(\[Web발신\]|입력\s*해|입력\s*하|타인|노출|유출|유효\s*시간|발급|로그인|본인이\s*요청|enter\s*(this\s*)?code|do\s*not\s*share)""",
        RegexOption.IGNORE_CASE
    )

    private val expiryMinRegex = Regex(
        """(\d{1,2})\s*분\s*(이내|동안|간|후\s*만료|유효)""",
        RegexOption.IGNORE_CASE
    )

    private val negativeMasks = listOf(
        Regex("""https?://\S+""", RegexOption.IGNORE_CASE),
        Regex("""(?:\+82[-\s]?|0)(?:1[016789]|2|[3-6]\d|70)[-\s]?\d{3,4}[-\s]?\d{4}"""),
        Regex("""\b(?:15\d{2}|16\d{2}|18\d{2})[-\s]?\d{4}\b"""),
        Regex("""\d{1,3}(?:,\d{3})+(?:\.\d+)?\s*(?:원|KRW|포인트|P|캐시|점|명|건|개)?""", RegexOption.IGNORE_CASE),
        Regex("""\d+\s*(?:원|만원|천원|KRW|USD|달러|엔|유로|%|프로|퍼센트|MB|GB|KB|km|kg|시간|분|초|일|개월|년|회|차|층|호|동|번지|명|건|개)""", RegexOption.IGNORE_CASE),
        Regex("""(?:KRW|USD|￦|\$)\s*\d[\d,.]*""", RegexOption.IGNORE_CASE),
        Regex("""(?:19|20)\d{2}[-./]\d{1,2}[-./]\d{1,2}"""),
        Regex("""\b\d{1,2}[-./]\d{1,2}\b"""),
        Regex("""\b\d{1,2}:\d{2}(?::\d{2})?\b"""),
        Regex("""[가-힣A-Za-z]+카드\s*\(?\d{4}\)?"""),
        Regex("""[가-힣]{2,6}\(\d{4}\)"""),
        Regex("""(?:끝자리|카드번호|계좌번호?|계좌|운송장|송장번호?|주문번호?|예약번호?|회원번호?|사업자번호?)\s*[:：]?\s*[\d\-*]{4,24}""", RegexOption.IGNORE_CASE),
        Regex("""\*{2,}[-\s]?\d{4}"""),
        Regex("""\b\d{3,4}-\d{2,4}-\d{4,8}\b"""),
        Regex("""(?<!\d)\d{9,}(?!\d)""")
    )

    private val prefixedOtpRegex = Regex("""(?<![A-Za-z0-9])[A-Z]-(\d{4,8})(?!\d)""")
    private val splitSixRegex = Regex("""(?<!\d)(\d{3})[-\s](\d{3})(?!\d)""")
    private val digitsRegex = Regex("""(?<!\d)(\d{4,8})(?!\d)""")

    private val authAppHints = setOf(
        "com.sktelecom.tauth", "com.kt.ktauth", "com.lguplus.smartotp",
        "viva.republica.toss", "com.google.android.apps.authenticator2",
        "com.azure.authenticator", "com.authy.authy", "com.nhn.android.search",
        "pass", "토스", "네이버", "google", "sms"
    )

    private data class Candidate(
        val code: String,
        val start: Int,
        val end: Int,
        val isSplit: Boolean = false,
        val isPrefixed: Boolean = false
    )

    fun parse(text: String?, sourceApp: String = "SMS", sender: String = ""): OtpMatch? {
        if (text.isNullOrBlank()) return null

        val normalized = text.replace('\u3000', ' ').replace("\r\n", "\n").replace('\r', '\n')

        val keywordSpans = mutableListOf<Pair<Int, Int>>()
        for (m in strongKeywords.findAll(normalized)) {
            keywordSpans.add(m.range.first to (m.range.last + 1))
        }

        val hasPaymentNoise = paymentNoise.containsMatchIn(normalized)
        var hasStrong = keywordSpans.isNotEmpty()

        if (!hasStrong && !hasPaymentNoise) {
            for (m in approvalKeyword.findAll(normalized)) {
                keywordSpans.add(m.range.first to (m.range.last + 1))
                hasStrong = true
            }
        }

        val hasSupport = supportKeywords.containsMatchIn(normalized)
        val isAuthApp = authAppHints.contains(sourceApp.lowercase()) ||
            sender.contains("PASS", ignoreCase = true) ||
            sender.contains("인증")

        if (!hasStrong && !(isAuthApp && hasSupport)) {
            return null
        }

        val maskedChars = normalized.toCharArray()
        for (re in negativeMasks) {
            for (m in re.findAll(normalized)) {
                for (i in m.range) {
                    if (i < maskedChars.size) maskedChars[i] = ' '
                }
            }
        }
        val masked = String(maskedChars)

        val candidates = mutableListOf<Candidate>()
        val seenPos = mutableSetOf<String>()

        for (m in prefixedOtpRegex.findAll(masked)) {
            val g = m.groups[1] ?: continue
            val key = "${g.range.first}:${g.value.length}"
            if (seenPos.add(key)) {
                candidates.add(Candidate(g.value, m.range.first, m.range.last + 1, isPrefixed = true))
            }
        }

        for (m in digitsRegex.findAll(masked)) {
            val g = m.groups[1] ?: continue
            val key = "${g.range.first}:${g.value.length}"
            if (seenPos.add(key)) {
                candidates.add(Candidate(g.value, g.range.first, g.range.last + 1))
            }
        }

        if (hasStrong) {
            for (m in splitSixRegex.findAll(masked)) {
                val joined = m.groupValues[1] + m.groupValues[2]
                candidates.add(Candidate(joined, m.range.first, m.range.last + 1, isSplit = true))
            }
        }

        if (candidates.isEmpty()) return null

        var best: Candidate? = null
        var bestScore = 0.0

        for (c in candidates) {
            val looksLikeYear = c.code.length == 4 && (c.code.startsWith("19") || c.code.startsWith("20"))
            val minDist = computeMinDistance(c.start, c.end, keywordSpans)
            if (looksLikeYear && !c.isPrefixed && minDist > 12) continue

            var score = 0.0
            if (hasStrong) score += 0.55
            else if (isAuthApp && hasSupport) score += 0.45

            if (hasSupport) score += 0.12

            score += when (c.code.length) {
                6 -> 0.15
                4, 5 -> 0.06
                7, 8 -> 0.08
                else -> 0.0
            }

            if (c.isPrefixed) score += 0.15
            if (c.isSplit) {
                if (minDist > 25) continue
                score += 0.05
            }

            if (hasBracketOrColonFraming(normalized, c.start, c.end)) {
                score += 0.12
            }

            if (keywordSpans.isNotEmpty()) {
                score += when {
                    minDist <= 8 -> 0.25
                    minDist <= 22 -> 0.20
                    minDist <= 45 -> 0.12
                    minDist <= 85 -> 0.04
                    else -> -0.20
                }
            }

            if (appearsRightAfterKeyword(c.start, keywordSpans)) {
                score += 0.08
            }

            if (hasPaymentNoise && minDist > 25) {
                score -= 0.30
            }

            score = min(1.0, score)
            if (score > bestScore) {
                bestScore = score
                best = c
            }
        }

        val winner = best ?: return null
        if (bestScore < 0.70) return null

        var expiresSec = 180
        val em = expiryMinRegex.find(normalized)
        if (em != null) {
            val mins = em.groupValues[1].toIntOrNull()
            if (mins != null && mins in 1..30) {
                expiresSec = mins * 60
            }
        }

        val cleanPreview = normalized.replace('\n', ' ').trim()
        val preview = if (cleanPreview.length > 120) cleanPreview.substring(0, 117) + "..." else cleanPreview

        return OtpMatch(
            code = winner.code,
            sourceApp = sourceApp.ifBlank { "SMS" },
            sender = sender,
            previewText = preview,
            expiresInSec = expiresSec,
            confidence = round(bestScore * 100.0) / 100.0
        )
    }

    private fun computeMinDistance(start: Int, end: Int, spans: List<Pair<Int, Int>>): Int {
        if (spans.isEmpty()) return 999
        var best = Int.MAX_VALUE
        for ((ks, ke) in spans) {
            val d = when {
                end <= ks -> ks - end
                start >= ke -> start - ke
                else -> 0
            }
            if (d < best) best = d
        }
        return best
    }

    private fun appearsRightAfterKeyword(start: Int, spans: List<Pair<Int, Int>>): Boolean {
        for ((_, ke) in spans) {
            if (start >= ke && (start - ke) <= 22) return true
        }
        return false
    }

    private fun hasBracketOrColonFraming(text: String, start: Int, end: Int): Boolean {
        if (start > 0 && end < text.length) {
            val before = text[start - 1]
            val after = text[end]
            if ((before == '[' && after == ']') || (before == '(' && after == ')') ||
                (before == '<' && after == '>') || (before == '"' && after == '"') ||
                (before == '\'' && after == '\'')
            ) {
                return true
            }
        }
        val lookback = (start - 4).coerceAtLeast(0)
        for (i in (start - 1) downTo lookback) {
            val ch = text[i]
            if (ch == ':' || ch == '：') return true
            if (!ch.isWhitespace()) break
        }
        return false
    }
}
