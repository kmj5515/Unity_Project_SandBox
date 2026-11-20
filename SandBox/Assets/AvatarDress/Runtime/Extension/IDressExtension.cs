namespace AvatarDress
{
    /// <summary>
    /// 아이템 프리팹(DressPiece 와 같은 GameObject)에 붙여 아이템 고유 동작을 넣는 확장 지점.
    /// 예: 파티클 재생, 애니메이터 오버라이드, 얼굴 블렌드셰이프 보정.
    /// 아이템 데이터(DressItemDefinition)에는 넣지 않고 프리팹 쪽 컴포넌트로 둔다.
    /// </summary>
    public interface IDressExtension
    {
        void OnEquipped(in DressContext context);
        void OnUnequipped(in DressContext context);
    }

    public readonly struct DressContext
    {
        public DressContext(DressController controller, EquippedItem item)
        {
            Controller = controller;
            Item = item;
        }

        public DressController Controller { get; }
        public EquippedItem Item { get; }
        public AvatarRig Rig => Controller.Rig;
        public SkeletonBinder Binder => Controller.Binder;
    }
}
