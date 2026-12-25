namespace RouterTests;

public class AddressTests
{
    [Theory]
    [InlineData("/", new string[0])]
    [InlineData("/orders/5", new[] { "orders", "5" })]
    [InlineData("/orders/5/", new[] { "orders", "5" })]
    [InlineData("/caf%C3%A9/a%2Fb", new[] { "café", "a/b" })]
    public void Segments(string address, string[] expected) => Assert.Equal(expected, Address.Parse(address).Segments);

    [Fact]
    public void Parts()
    {
        var address = Address.Parse("/orders?page=2&tag=a+b&tag=c%26d&done#my%20notes");
        Assert.Equal("/orders", address.Path);
        Assert.Equal("2", address.Query["page"]);
        Assert.Equal(["a b", "c&d"], address.Query.GetAll("tag"));
        Assert.Equal("", address.Query["done"]);
        Assert.Null(address.Query["other"]);
        Assert.Equal("my notes", address.Hash);
        Assert.Equal("/orders?page=2&tag=a%20b&tag=c%26d&done#my%20notes", address);
    }

    [Theory]
    [InlineData("/orders", "page", "2", "/orders?page=2")]
    [InlineData("/orders?page=1&sort=name#top", "page", "2", "/orders?page=2&sort=name")]
    [InlineData("/orders?tag=a&tag=b", "tag", "c", "/orders?tag=c")]
    [InlineData("/orders?page=2", "page", null, "/orders")]
    [InlineData("/orders", "q", "a&b=c", "/orders?q=a%26b%3Dc")]
    public void Query_values_can_be_changed(string address, string name, string? value, string expected) =>
        Assert.Equal(expected, Address.Parse(address).WithQuery(name, value));

    [Fact]
    public void Equal_when_the_text_is()
    {
        Assert.Equal(Address.Parse("/a?b=1"), Address.Parse("/a?b=1"));
        Assert.NotEqual(Address.Parse("/a?b=1"), Address.Parse("/a?b=2"));
    }
}
