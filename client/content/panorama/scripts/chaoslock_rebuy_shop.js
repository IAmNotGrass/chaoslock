(function () {
    "use strict";
    var lastCards;

    function attachDrag(api) {
        var box = api.find("RebuyWindow");
        var host = api.host;
        var hud = host.GetParent();
        var lastWidth = 0, lastHeight = 0, lastX, lastY;

        function track() {
            if (!host.IsValid()) return;
            var open = host.BHasClass("gShopOpen");
            var width = host.actuallayoutwidth, height = host.actuallayoutheight;
            if (open && width > 0 && height > 0 && box.actuallayoutheight > 0) {
                var delta = box.GetDragPosition();
                var x = width * 0.02 + delta.x, y = height * 0.20 + delta.y;
                if (lastWidth !== width || lastHeight !== height) {
                    x = Number(hud.GetAttributeString("chaoslock_rebuy_x", "0.02")) * width;
                    y = Number(hud.GetAttributeString("chaoslock_rebuy_y", "0.20")) * height;
                }
                x = Math.min(Math.max(0, width - box.actuallayoutwidth), Math.max(0, x));
                y = Math.min(Math.max(0, height - box.actuallayoutheight), Math.max(0, y));
                var dx = x - width * 0.02, dy = y - height * 0.20;
                if (Math.abs(dx - delta.x) > 0.5 || Math.abs(dy - delta.y) > 0.5) box.SetDragPosition(dx, dy);
                if (lastX !== x || lastY !== y || lastWidth !== width || lastHeight !== height) {
                    hud.SetAttributeString("chaoslock_rebuy_x", String(x / width));
                    hud.SetAttributeString("chaoslock_rebuy_y", String(y / height));
                    lastX = x;
                    lastY = y;
                }
                lastWidth = width;
                lastHeight = height;
            }
            $.Schedule(open ? 0.05 : 0.15, track);
        }
        track();
    }

    function addCard(api, list, item, index) {
        var button = $.CreatePanel("Button", list, "item" + index);
        button.AddClass("RebuyItem");
        button.hittestchildren = false;
        if (item.icon) {
            var icon = $.CreatePanel("Image", button, "");
            icon.SetImage(item.icon);
        }
        var details = $.CreatePanel("Panel", button, "");
        details.AddClass("RebuyDetails");
        var name = $.CreatePanel("Label", details, "");
        name.AddClass("RebuyName");
        name.text = item.name;
        var price = $.CreatePanel("Label", details, "");
        price.AddClass("RebuyPrice");
        price.text = item.price;
        button.SetPanelEvent("onactivate", function () { api.send("buy", item.id); });
    }

    DWAddon.register({
        init: attachDrag,
        render: function (api, state) {
            if (state.cards === undefined || state.cards === lastCards) return;
            var cards = JSON.parse(state.cards);
            var list = api.find("RebuyItems");
            list.RemoveAndDeleteChildren();
            cards.forEach(function (item, index) { addCard(api, list, item, index); });
            lastCards = state.cards;
        }
    });
})();
