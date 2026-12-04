using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;

namespace CloudflareOne_Fluent.Controls;

internal static class NetworkActions
{
    internal static async Task ChooseVirtualNetworkAsync(FrameworkElement owner, MainPageViewModel model)
    {
        await model.ReadFeatureAsync("vnets");
        if (model.ErrorVisible) return;
        var networks = model.VirtualNetworks.ToArray();
        if (networks.Length == 0) { model.Notice = "No virtual networks are available for this account."; return; }
        await ActionDialogs.ChoiceAsync(owner, "Virtual network", "Network",
            networks.Select(network => network.Active ? $"{network.Name} (current)" : network.Name).ToArray(), async index =>
            {
                if (networks[index].Active) return true;
                if (!await model.SetVirtualNetworkAsync(networks[index].Id)) return false;
                await model.ReadFeatureAsync("vnets");
                return !model.ErrorVisible;
            });
    }
}
