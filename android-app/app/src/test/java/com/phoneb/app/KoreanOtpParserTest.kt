package com.phoneb.app

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class KoreanOtpParserTest {

    @Test
    fun positiveKoreanOtpCases_allExtractedAccurately() {
        val cases = listOf(
            // 1~10: Major Korean platforms, SMS, KakaoTalk AlimTalk, PASS, Toss, Naver
            Triple("[Web발신]\n[네이버] 인증번호 [482910]을 입력해주세요. (3분 이내)", "SMS", "482910"),
            Triple("[카카오] 본인확인 인증번호는 904812 입니다. 타인 노출 금지", "카카오톡", "904812"),
            Triple("[PASS] 본인인증번호(6자리): 173920 유효시간 3분", "PASS", "173920"),
            Triple("[토스] 로그인 인증번호 582014를 5분 이내에 입력해 주세요.", "토스", "582014"),
            Triple("[Web발신] [신한카드] 12/25 15:30 50,000원 결제 본인확인 인증번호 [849201] (타인노출금지)", "SMS", "849201"),
            Triple("[KB국민은행] 스마트뱅킹 일회용 인증번호 391847 입니다. 고객센터 1588-9999", "SMS", "391847"),
            Triple("[우리은행] 휴대폰 본인인증 확인코드 : 716402 (유효시간 3분)", "SMS", "716402"),
            Triple("[하나카드] 온라인 결제 인증번호는 049281입니다. 신한(1234) 10,000원", "SMS", "049281"),
            Triple("[쿠팡] 인증번호 [295104]를 입력해주세요. 타인 유출 주의", "SMS", "295104"),
            Triple("[배달의민족] 휴대폰 인증번호 6381을 입력해주세요.", "SMS", "6381"),
            // 11~20: Global & 4~8 digits & prefixed & split formats
            Triple("G-482910 is your Google verification code.", "Google", "482910"),
            Triple("Your Apple ID verification code is: 519 284. Do not share it.", "SMS", "519284"),
            Triple("[Microsoft] 계정 보안 코드: 8492017 (5분 동안 유효)", "SMS", "8492017"),
            Triple("[Discord] 2FA security code: 12345678", "Discord", "12345678"),
            Triple("[Steam] 스팀 로그인 코드: 59201", "SMS", "59201"),
            Triple("[카카오뱅크] 본인확인 OTP 664019를 입력하세요. 문의 1599-3333", "카카오뱅크", "664019"),
            Triple("[농협] NH인증번호 <773812> 정확히 입력하시기 바랍니다.", "SMS", "773812"),
            Triple("[정부24] 간편인증 확인코드: 448102 (2026-12-25 14:20)", "카카오톡", "448102"),
            Triple("[넥슨] 보안코드 910482를 입력해 주세요. (010-1234-5678)", "SMS", "910482"),
            Triple("[당근] 인증번호 381920 — 02-1234-5678 문의", "SMS", "381920"),
            // 21~24: Tricky multi-number messages with dates/times/money/phones
            Triple("[Web발신] 2026.12.25 18:45 삼성카드(4567) 125,000원 결제용 인증번호 602914 (문의 1588-8700)", "SMS", "602914"),
            Triple("[NICE평가정보] 본인확인 인증번호[001928]를 입력해주세요. 3분 이내", "SMS", "001928"),
            Triple("[KCB] 휴대폰 본인확인 문자 인증번호: 839-201", "SMS", "839201"),
            Triple("[업비트] 출금 확인코드 991204 (5분 이내 입력)", "업비트", "991204")
        )

        for ((text, app, expected) in cases) {
            val res = KoreanOtpParser.parse(text, app, app)
            assertNotNull("Expected OTP $expected for: $text", res)
            assertEquals("Wrong code for: $text", expected, res!!.code)
            assertTrue("Confidence too low (${res.confidence}) for: $text", res.confidence >= 0.70)
        }
    }

    @Test
    fun expiryMinutesExtractedCorrectly() {
        val r5 = KoreanOtpParser.parse("[토스] 인증번호 582014를 5분 이내에 입력하세요.", "토스", "토스")
        assertNotNull(r5)
        assertEquals(300, r5!!.expiresInSec)

        val rDefault = KoreanOtpParser.parse("[네이버] 인증번호 482910", "SMS", "네이버")
        assertNotNull(rDefault)
        assertEquals(180, rDefault!!.expiresInSec)
    }

    @Test
    fun negativeNonOtpCases_zeroFalsePositives() {
        val nonOtpMessages = listOf(
            // 1~14: Real-world Korean messages that MUST NOT trigger OTP
            "[Web발신] [신한카드] 신한(1234) 12/25 15:30 50,000원 일시불 승인 누적 450,000원",
            "[KB국민카드] 국민카드(5678) 12/25 14:20 45,000원 일시불 승인번호 48291032",
            "[카카오뱅크] 110-123-456789 입금 100,000원 잔액 2,450,000원",
            "[쿠팡] 로켓배송 완료! 주문번호 20261225998877 송장번호 684920123456",
            "[CJ대한통운] 운송장번호 651234567890 오늘 14:00~16:00 배송 예정",
            "고객센터 1588-1234 또는 010-9876-5432로 연락 주세요.",
            "오늘 저녁 19:30 강남역 4번출구 앞에서 보자! 12/25",
            "[배달의민족] 주문하신 치킨이 약 30분 후 도착 예정입니다. 결제금액 23,000원",
            "[스타벅스] 아메리카노 4,500원 결제 완료 (카드 끝자리 9012)",
            "[SKT] 12월 요금 65,000원 자동이체 예정입니다. 문의 114 / 1599-0011",
            "우리 아파트 104동 1205호 문 앞에 택배 놓았습니다.",
            "https://example.com/verify/123456 링크를 확인하세요.",
            "[이벤트] 2026년 신년 특가 50% 할인! 12월 25일까지",
            "[토스뱅크] 50,000원 송금 완료 · 잔액 1,200,000원"
        )

        for (msg in nonOtpMessages) {
            val res = KoreanOtpParser.parse(msg, "SMS", "발신자")
            assertNull("False positive OTP (${res?.code}) for: $msg", res)
        }
    }
}
