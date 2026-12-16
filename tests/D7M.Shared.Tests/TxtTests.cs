using D7M.Core;

namespace D7M.Shared.Tests;

public class TxtTests
{
    [Fact]
    public void In_reads_the_language_file_and_fills_the_placeholders()
    {
        Assert.Equal("Apache isn't installed.", Txt.In("en", "notInstalled", "Apache"));
        Assert.Equal("Apache غير مثبت.", Txt.In("ar", "notInstalled", "Apache"));
        // A value with braces is text, not another placeholder.
        Assert.Contains("{1}", Txt.In("en", "certFail", "{1}", "x"));
    }

    [Fact]
    public void In_shares_the_interfaces_own_strings()
    {
        Assert.Equal("Running", Txt.In("en", "running"));
        Assert.NotEqual("Running", Txt.In("fr", "running"));
    }

    [Fact]
    public void In_falls_back_to_English_then_to_the_key()
    {
        Assert.Equal("Running", Txt.In("xx", "running"));
        Assert.Equal("noSuchKey", Txt.In("ar", "noSuchKey"));
    }

    [Fact]
    public void AppError_is_English_in_the_log_and_translated_for_the_user()
    {
        var ex = new AppError("pwEmpty");
        var before = Txt.Language;
        try
        {
            Txt.Language = () => "ar";
            Assert.Equal("The new password is empty.", ex.Message);
            Assert.Equal("كلمة المرور الجديدة فاضية.", Txt.Of(ex));
            Assert.Equal("from Windows", Txt.Of(new Exception("from Windows")));
            Assert.True(Txt.Rtl);
        }
        finally { Txt.Language = before; }
    }
}
