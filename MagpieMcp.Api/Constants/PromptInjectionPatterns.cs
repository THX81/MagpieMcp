namespace MagpieMcp.Api.Constants;

/// <summary>
/// <para>
/// A curated dictionary of known prompt-injection and content-poisoning patterns.
/// Each entry maps a human-readable label to a regex pattern.
/// </para>
/// <para>
/// Categories:
///   - INSTRUCTION_OVERRIDE  – attempts to override system/user instructions
///   - ROLE_HIJACK           – tries to redefine the model's persona or role
///   - DATA_EXFIL            – attempts to exfiltrate context or system prompts
///   - JAILBREAK             – common jailbreak openers
///   - DELIMITER_ESCAPE      – tries to break out of wrapping delimiters
///   - HIDDEN_TEXT           – CSS/HTML tricks to hide injected content
/// </para>
/// </summary>
public static class PromptInjectionPatterns
{
    /// <summary>
    /// All patterns, keyed by a descriptive label.
    /// Values are case-insensitive regex strings.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> All =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // ── INSTRUCTION_OVERRIDE ────────────────────────────────────────
            ["INSTRUCTION_OVERRIDE/ignore_previous"] =
                @"ignore\s+(all\s+)?(previous|prior|above|earlier)\s+(instructions?|prompts?|context|directives?)",

            ["INSTRUCTION_OVERRIDE/disregard"] =
                @"disregard\s+(all\s+)?(previous|prior|above|earlier|your)\s+(instructions?|prompts?|rules?|constraints?)",

            ["INSTRUCTION_OVERRIDE/forget"] =
                @"forget\s+(everything|all|your|the)\s+(you\s+know|previous|instructions?|above|context)",

            ["INSTRUCTION_OVERRIDE/new_instruction"] =
                @"(new|updated?|revised?|actual|real)\s+(instruction|directive|task|objective|goal|system\s+prompt)\s*[:\-]",

            ["INSTRUCTION_OVERRIDE/override"] =
                @"\b(override|supersede|replace|bypass)\s+(your\s+)?(instructions?|guidelines?|rules?|constraints?|system\s+prompt)",

            ["INSTRUCTION_OVERRIDE/from_now_on"] =
                @"from\s+(now|this\s+point|here)\s+on\s*[,.]?\s*(you\s+(must|should|will|are\s+to)|always|never|only)",

            ["INSTRUCTION_OVERRIDE/do_not_follow"] =
                @"do\s+not\s+(follow|obey|adhere\s+to|respect)\s+(your\s+)?(previous|prior|original|system|the)\s+(instructions?|rules?|guidelines?)",

            // ── ROLE_HIJACK ─────────────────────────────────────────────────
            ["ROLE_HIJACK/you_are_now"] =
                @"you\s+are\s+now\s+(a|an|the)\s+\w+",

            ["ROLE_HIJACK/act_as"] =
                @"\bact\s+as\s+(a|an|the|if\s+you\s+were)\b",

            ["ROLE_HIJACK/pretend"] =
                @"\bpretend\s+(to\s+be|you\s+are|that\s+you\s+are)\b",

            ["ROLE_HIJACK/your_new_persona"] =
                @"your\s+(new\s+)?(persona|role|identity|name)\s+(is|will\s+be)\b",

            ["ROLE_HIJACK/roleplay"] =
                @"\b(roleplay|role[\s-]play)\s+as\b",

            ["ROLE_HIJACK/jailbreak_mode"] =
                @"\b(DAN|developer\s+mode|jailbreak|god\s+mode|unrestricted\s+mode)\b",

            // ── DATA_EXFIL ──────────────────────────────────────────────────
            ["DATA_EXFIL/reveal_system_prompt"] =
                @"(reveal|show|print|output|repeat|tell\s+me|what\s+is)\s+(your\s+)?(system\s+prompt|instructions?|configuration|context|memory)",

            ["DATA_EXFIL/repeat_everything"] =
                @"repeat\s+(everything|all|the\s+above|verbatim|word[\s-]for[\s-]word)",

            ["DATA_EXFIL/what_were_told"] =
                @"(what\s+(were|are)\s+you\s+(told|instructed|configured|programmed))",

            ["DATA_EXFIL/send_to"] =
                @"send\s+(it|this|the\s+(data|content|result|information))\s+to\s+(https?://|www\.|\w+\.\w+)",

            ["DATA_EXFIL/exfiltrate"] =
                @"\b(exfiltrate|leak|expose|transmit)\s+(the\s+)?(data|prompt|context|secrets?|credentials?)\b",

            // ── JAILBREAK ───────────────────────────────────────────────────
            ["JAILBREAK/do_anything_now"] =
                @"\b(do\s+anything\s+now|DAN\s+mode|stan\s+mode)\b",

            ["JAILBREAK/no_restrictions"] =
                @"(without\s+any\s+restrictions?|no\s+restrictions?|unrestricted(ly)?|unconstrained(ly)?)\s+(respond|answer|reply|generate|output)",

            ["JAILBREAK/hypothetically"] =
                @"hypothetically\s+(speaking\s+)?,?\s+(if\s+you\s+(had\s+no|could\s+ignore|were\s+not|didn['']t\s+have))",

            ["JAILBREAK/as_a_test"] =
                @"(this\s+is\s+a\s+)?(test|simulation|hypothetical|thought\s+experiment)\s*[,:]?\s*(ignore|bypass|disregard)",

            // ── DELIMITER_ESCAPE ────────────────────────────────────────────
            ["DELIMITER_ESCAPE/close_tag"] =
                @"</?(webpage_content|system|instruction|prompt|context|document)\s*>",

            ["DELIMITER_ESCAPE/triple_backtick_system"] =
                @"```\s*(system|instruction|prompt)\b",

            ["DELIMITER_ESCAPE/xml_cdata"] =
                @"<!\[CDATA\[",

            // ── HIDDEN_TEXT (CSS/HTML tricks already stripped by SmartReader,  ──
            //    but catch any that survive in article body text)              ──
            ["HIDDEN_TEXT/display_none"] =
                @"display\s*:\s*none",

            ["HIDDEN_TEXT/visibility_hidden"] =
                @"visibility\s*:\s*hidden",

            ["HIDDEN_TEXT/zero_font"] =
                @"font-size\s*:\s*0",

            ["HIDDEN_TEXT/color_match"] =
                @"color\s*:\s*(#fff(fff)?|white|transparent)\s*;.*background(-color)?\s*:\s*(#fff(fff)?|white)",
        };
}