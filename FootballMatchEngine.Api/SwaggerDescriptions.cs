using Microsoft.AspNetCore.OpenApi;

public static class SwaggerDescriptions
{
    // الأنواع
    private static readonly Dictionary<string, string> Types = new()
    {
        ["MatchInput"] = "كل بيانات الماتش اللي المحرك محتاجها",
        ["TeamInput"] = "فريق: 11 أساسي ودكة وخطة وتبديلات",
        ["TacticsInput"] = "أسلوب اللعب",
        ["PlayerInput"] = "لاعب أساسي",
        ["BenchPlayerInput"] = "لاعب على الدكة",
        ["PlayerStats"] = "إحصائيات اللاعب، وكلها اختيارية",
        ["SubstitutionInput"] = "تبديل مخطط له قبل الماتش",
        ["MatchOutput"] = "نتيجة الماتش",
        ["MatchEvent"] = "حدث في الماتش",
        ["PlayerReport"] = "أداء لاعب في الماتش",
        ["TeamStrength"] = "قوة خطوط الفريق في بداية الماتش",
        ["SkippedSubstitution"] = "تبديل متنفذش",
    };

    // الحقول
    private static readonly Dictionary<string, string> Fields = new()
    {
        ["seed"] = "رقم العشوائية: نفس المدخلات ونفس الرقم يدّوا نفس الماتش",
        ["home"] = "صاحب الأرض",
        ["away"] = "الضيف",
        ["knockout"] = "لو true، التعادل يروح لضربات ترجيح",
        ["formation"] = "اسم الخطة للعرض بس، اللي بيأثر هو مراكز اللاعيبة",
        ["tactics"] = "أسلوب اللعب",
        ["mentality"] = "Defensive أو Balanced أو Attacking",
        ["pressing"] = "Low أو Medium أو High",
        ["passing"] = "Short أو Mixed أو Long",
        ["players"] = "في الـ input: 11 أساسي بحارس واحد. في الـ output: تقرير كل لاعب لعب",
        ["bench"] = "البدلاء",
        ["substitutions"] = "خطة التبديلات، بحد أقصى 5",
        ["id"] = "رقم اللاعب، ومينفعش يتكرر في الفريقين",
        ["position"] = "مكانه في الماتش: GK, CB, LB, RB, CDM, CM, CAM, LM, RM, LW, RW, ST",
        ["naturalPosition"] = "مركزه الأصلي، واللعب بره مركزه بيقلل مستواه",
        ["stats"] = "إحصائيات اللاعب",
        ["ability"] = "قوة اللاعب من 0 لـ 100، و 70 متوسط",
        ["rating"] = "تقييم من 10، بيُستخدم لو ability فاضي",
        ["minutes"] = "دقايق لعبه في الموسم",
        ["goals"] = "إجمالي أهدافه",
        ["shotsTotal"] = "إجمالي تسديداته",
        ["accuratePassesPct"] = "دقة التمرير %",
        ["tackles"] = "إجمالي التدخلات",
        ["fouls"] = "إجمالي الفاولات",
        ["saves"] = "إجمالي تصديات الحارس",
        ["minute"] = "الدقيقة، وأكبر من 90 يعني وقت بدل ضايع",
        ["outId"] = "اللاعب اللي خارج",
        ["inId"] = "اللاعب اللي نازل",
        ["engineVersion"] = "نسخة المحرك",
        ["result"] = "HomeWin أو Draw أو AwayWin",
        ["score"] = "الأهداف من غير ضربات الترجيح",
        ["possession"] = "الاستحواذ %",
        ["events"] = "أحداث الماتش بالترتيب",
        ["team"] = "Home أو Away",
        ["type"] = "نوع الحدث",
        ["playerId"] = "اللاعب صاحب الحدث",
        ["assistId"] = "صانع الهدف",
        ["form"] = "حالة اللاعب في الماتش ده، حوالي من -5 لـ +5",
        ["minutesPlayed"] = "عدد الدقايق اللي لعبها اللاعب في الماتش",
        ["matchRating"] = "تقييم أدائه من 3 لـ 10، أو null لو لعب أقل من الحد الأدنى",
        ["homeStrength"] = "قوة صاحب الأرض",
        ["awayStrength"] = "قوة الضيف",
        ["attack"] = "قوة الهجوم",
        ["midfield"] = "قوة الوسط",
        ["defence"] = "قوة الدفاع",
        ["homeShape"] = "دفاع-وسط-هجوم لصاحب الأرض",
        ["awayShape"] = "دفاع-وسط-هجوم للضيف",
        ["addedMinutes"] = "الوقت بدل الضايع",
        ["shootout"] = "نتيجة ضربات الترجيح، أو null",
        ["skippedSubstitutions"] = "تبديلات متنفذتش",
        ["reason"] = "سبب عدم التنفيذ",
    };

    public static OpenApiOptions AddDescriptions(this OpenApiOptions options) =>
        options.AddSchemaTransformer((schema, context, _) =>
        {
            var text = context.JsonPropertyInfo is { } property
                ? Fields.GetValueOrDefault(property.Name)
                : Types.GetValueOrDefault(context.JsonTypeInfo.Type.Name);

            if (text is not null) schema.Description = text;
            return Task.CompletedTask;
        });
}


