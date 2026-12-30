using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Models.Messages.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// Messages with a code that signs somebody in, which nobody but the user may read.
public sealed class CodeRulesTests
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
    [InlineData("The password is Blue-Kite7")]
    [InlineData("Senha: azul_verde")]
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
    [InlineData("A password is required for the page")]
    [InlineData("Did you change your password?")]
    public void OtherTextsStayReadable(string? text)
    {
        Assert.False(CodeRules.Has(text));
        Assert.Equal(text ?? "", CodeRules.Hide(text ?? ""));
    }

    // An email with a code often says when something is as well. Only the code and a password go.
    [Theory]
    [InlineData(
        "Your code is 482913. It expires in 10 minutes.",
        "Your code is [code]. It expires in 10 minutes."
    )]
    [InlineData(
        "The visit is on March 3, 2027 at 14:30. The code of the door is 4417.",
        "The visit is on March 3, 2027 at 14:30. The code of the door is [code]."
    )]
    [InlineData(
        "Votre code : 482 913, valable le 12 janvier 2027",
        "Votre code : [code], valable le 12 janvier 2027"
    )]
    [InlineData("Confirmation code: KX7-29PQ", "Confirmation code: [code]")]
    [InlineData(
        "User: ana\nPassword: Blue-Kite7!\nBring your card.",
        "User: ana\nPassword: [code]\nBring your card."
    )]
    [InlineData("A senha \u00e9 azulverde. At\u00e9 sexta!", "A senha \u00e9 [code] At\u00e9 sexta!")]
    [InlineData("Le mot de passe est \u00ab soleil42 \u00bb.", "Le mot de passe est \u00ab [code] \u00bb.")]
    [InlineData("Your order 482913 is on its way", "Your order 482913 is on its way")]
    [InlineData("Call me at 604 555 0142 about the lunch", "Call me at 604 555 0142 about the lunch")]
    public void AnEmailLosesOnlyItsCode(string text, string read) =>
        Assert.Equal(read, CodeRules.Safe(MessageChannels.Email, text));

    // The word and the code can stand in different sentences, but not in different parts of a long text.
    [Fact]
    public void ANumberFarFromTheWordIsNoCode()
    {
        var text = $"The code follows. {new string('x', 150)} 482913 {new string('y', 400)} Order 771204.";
        Assert.Equal(text.Replace("482913", CodeRules.Gap), CodeRules.Safe(MessageChannels.Email, text));
        Assert.Equal(CodeRules.Hidden, CodeRules.Safe(MessageChannels.Sms, text));
    }
}
