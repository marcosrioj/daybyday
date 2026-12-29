using DayByDay.Sms.Business.Message.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// Texts with a code that signs somebody in, which nobody but the user may read.
public sealed class SmsCodeRulesTests
{
    [Theory]
    [InlineData("Your verification code is 482913")]
    [InlineData("482913 is your code. Never share it.")]
    [InlineData("Your WhatsApp Business code: 482-913")]
    [InlineData("G-482913 is your Google verification code.")]
    [InlineData("Code 4829 13 is wrong, use 482 913 for your code")]
    [InlineData("Votre code de v\u00e9rification est 4829")]
    [InlineData("Seu c\u00f3digo do WhatsApp: 482-913")]
    [InlineData("Su contrase\u00f1a temporal es 48291377")]
    [InlineData("Mot de passe \u00e0 usage unique : 482913")]
    [InlineData("Use 482913 to sign in to Example")]
    [InlineData("Your PIN is 4821")]
    [InlineData("OTP 482913 for a payment of $20")]
    [InlineData("The code of the door is 4417")]
    public void ACodeIsRecognized(string text)
    {
        Assert.True(CodeRules.Has(text));
        Assert.Equal(CodeRules.Hidden, CodeRules.Hide(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Your appointment is on January 8, 2027 at 3 pm")]
    [InlineData("Call me at 604 555 0142")]
    [InlineData("Your order 482913 is on its way")]
    [InlineData("Use the promo code SAVE20 until Friday")]
    [InlineData("The dress code is formal")]
    [InlineData("Building code meeting on March 3 2027")]
    [InlineData("I will pin the note to door 12")]
    public void OtherTextsStayReadable(string? text)
    {
        Assert.False(CodeRules.Has(text));
        Assert.Equal(text ?? "", CodeRules.Hide(text ?? ""));
    }
}
