using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace VerkApp;

public partial class Widget
{
    public static async Task<string> RenderAsync(object? model = null)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = model is null ? ParameterView.Empty :
            ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = model });
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var html = await renderer.RenderComponentAsync<Widget>(parameters);
            return html.ToHtmlString();
        });
    }
}
