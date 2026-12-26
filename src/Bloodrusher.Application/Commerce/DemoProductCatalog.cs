namespace Bloodrusher.Application.Commerce;

/// <summary>Single source of demo product identity, display data and RUB prices.</summary>
public sealed class DemoProductCatalog : IProductCatalog
{
    private static StoreProduct P(string id, string name, string category, string description, string image, long rubles,
        string? duration = null, string? notice = null, long? brAmount = null)
        => new(id, name, category, description, image, checked(rubles * 100), 0, "RUB", true, duration, notice, brAmount);

    private static readonly IReadOnlyList<StoreProduct> Items =
    [
        P("priv-legend", "LEGEND", "Привилегия", "Премиальный статус и косметический набор.", "laboratory", 1499, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("priv-premium", "PREMIUM", "Привилегия", "Статус PREMIUM на сервере.", "laboratory", 899, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("priv-vip", "VIP", "Привилегия", "Статус VIP на сервере.", "laboratory", 499, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("priv-elite", "ELITE", "Привилегия", "Статус ELITE на сервере.", "laboratory", 699, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("priv-hero", "HERO", "Привилегия", "Статус HERO на сервере.", "laboratory", 1999, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("priv-ultra", "ULTRA", "Привилегия", "Статус ULTRA на сервере.", "laboratory", 2499, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("priv-start", "START", "Привилегия", "Стартовый статус сервера.", "laboratory", 199, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("priv-titan", "TITAN", "Привилегия", "Статус TITAN на сервере.", "laboratory", 3499, "30 дней", "Права и игровые предметы в демо-режиме не выдаются."),
        P("pass-season-1", "BATTLE PASS", "Боевой пропуск", "Сезонный пропуск с дополнительной линейкой наград.", "battle", 249, "Сезон I", "Награды не выдаются в игру в локальной демо-сборке."),
        P("pass-season-1-plus", "BATTLE PASS PLUS", "Боевой пропуск", "Премиальный сезонный набор.", "battle", 399, "Сезон I", "Награды не выдаются в игру в локальной демо-сборке."),
        P("coins-500", "500 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 149, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 500),
        P("coins-1000", "1 000 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 249, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 1000),
        P("coins-2500", "2 500 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 499, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 2500),
        P("coins-5000", "5 000 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 799, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 5000),
        P("coins-10000", "10 000 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 1399, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 10000),
        P("coins-25000", "25 000 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 2999, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 25000),
        P("coins-50000", "50 000 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 4999, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 50000),
        P("coins-100000", "100 000 BR", "Коины", "Пакет игровой валюты Minecraft.", "genetics", 8999, null, "BR предназначены только для игры и не используются для оплаты товаров лаунчера.", 100000),
        P("surprise-kit", "Сюрпризный набор", "Набор предметов", "Демонстрационное описание игрового набора.", "winter", 299),
        P("builder-kit", "Набор строителя", "Набор предметов", "Демонстрационное описание набора строителя.", "winter", 199),
        P("explorer-kit", "Набор исследователя", "Набор предметов", "Демонстрационное описание набора исследователя.", "winter", 349),
        P("collector-kit", "Набор коллекционера", "Набор предметов", "Демонстрационное описание набора коллекционера.", "winter", 599),
        P("case-key", "Ключ от кейса", "Ключи и контейнеры", "Ключ для игрового контейнера.", "laboratory", 79),
        P("large-kit", "Большой набор", "Набор предметов", "Демонстрационное описание большого набора.", "winter", 799)
    ];

    public IReadOnlyList<StoreProduct> Products => Items;

    public StoreProduct? Find(string productId)
        => string.IsNullOrWhiteSpace(productId) ? null : Items.FirstOrDefault(x =>
            string.Equals(x.Id, productId, StringComparison.Ordinal));
}
