define(["baseView", "emby-button", "emby-input"], function (BaseView) {
    "use strict";
    var pluginId = "7ba62f99-24c1-466d-a7a8-45917cd092cc";

    function View(view) {
        BaseView.apply(this, arguments);
        view.querySelector("form").addEventListener("submit", function (event) {
            event.preventDefault();
            var status = view.querySelector(".igdbStatus");
            status.textContent = "Saving...";
            ApiClient.getPluginConfiguration(pluginId).then(function (config) {
                config.ClientId = view.querySelector("#igdbClientId").value.trim();
                var secret = view.querySelector("#igdbClientSecret").value;
                if (secret) config.ClientSecret = secret;
                return ApiClient.updatePluginConfiguration(pluginId, config);
            }).then(function () {
                view.querySelector("#igdbClientSecret").value = "";
                status.textContent = "Saved.";
            }).catch(function () {
                status.textContent = "Could not save credentials. Check the Emby server logs.";
            });
        });
    }

    Object.assign(View.prototype, BaseView.prototype);
    View.prototype.onResume = function () {
        BaseView.prototype.onResume.apply(this, arguments);
        var view = this.view;
        ApiClient.getPluginConfiguration(pluginId).then(function (config) {
            view.querySelector("#igdbClientId").value = config.ClientId || "";
            view.querySelector("#igdbClientSecret").value = "";
            view.querySelector(".igdbStatus").textContent = config.ClientId && config.ClientSecret
                ? "Credentials configured." : "Credentials not configured.";
        }).catch(function () {
            view.querySelector(".igdbStatus").textContent = "Could not load configuration.";
        });
    };
    return View;
});
