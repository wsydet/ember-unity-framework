#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
namespace Game.UI { public partial class GMPage {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, true); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, true); }
public override void OnShow() { GMReleaseView.Suppress(this, true); }

} }
#endif
