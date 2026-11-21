using System;
using UnityEngine;

namespace Ember.UI
{
    public readonly struct EUIViewportPresenterContext
    {
        public readonly RectTransform Container;
        public readonly EUIViewportGeometry Geometry;
        public readonly EUIViewportFill Fill;
        public readonly int Region;
        public readonly IEUIBackdropLease BorrowedBackdrop;
        public EUIViewportPresenterContext(RectTransform container, EUIViewportGeometry geometry,
            EUIViewportFill fill, int region, IEUIBackdropLease borrowedBackdrop)
        { Container = container; Geometry = geometry; Fill = fill; Region = region; BorrowedBackdrop = borrowedBackdrop; }
    }
    /// <summary>只拥有会话创建的装饰；不修改相机、路由和输入，不释放借入资源。</summary>
    public interface IEUIViewportPresenterFactory
    {
        IDisposable Create(in EUIViewportPresenterContext context);
    }
}
