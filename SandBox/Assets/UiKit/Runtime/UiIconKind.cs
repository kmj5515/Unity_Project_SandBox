namespace UiKit
{
    /// <summary>
    /// <see cref="UiIconElement"/>가 그릴 수 있는 아이콘. 이미지 에셋 없이 코드로 그린다.
    /// 이름은 데이터(예: DressTabLayout의 IconId)에서 문자열로도 쓰이니 바꾸지 않는다.
    /// </summary>
    public enum UiIconKind
    {
        None = 0,

        // 동작
        Back,
        Check,
        Dice,
        Sparkle,
        Star,
        Heart,
        Save,
        Trash,
        Undo,
        Hanger,

        // 옷
        Shirt,
        Pants,
        Hat,
        Socks,
        Shoes,
        Glasses,
        Ribbon,

        // 외형
        Face,
        Hair,
        Eye,
        Eyebrow,
        Mouth,
        Body,

        // HUD
        HangerShirt,
        Weather,
        Gear,
        Info,
    }
}
