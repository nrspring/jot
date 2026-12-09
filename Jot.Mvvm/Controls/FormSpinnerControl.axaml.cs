using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;

namespace Jot.Mvvm.Controls;

/// <summary>
/// A turning arrow. The turning is a composition animation, which the render thread does by itself: an animation made
/// in XAML is stepped by the UI thread, and stops while that is busy, which is just when a spinner is wanted.
/// </summary>
public partial class FormSpinnerControl : UserControl
{
    public FormSpinnerControl()
    {
        InitializeComponent();
        Glyph.SizeChanged += (_, _) => Turn();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
                Turn();
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Turn();
    }

    private void Turn()
    {
        if (!IsEffectivelyVisible || ElementComposition.GetElementVisual(Glyph) is not { } visual)
            return;

        visual.CenterPoint = new Vector3D(Glyph.Bounds.Width / 2, Glyph.Bounds.Height / 2, 0);

        var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
        animation.Target = "RotationAngle";
        animation.InsertKeyFrame(0f, 0f);
        animation.InsertKeyFrame(1f, MathF.Tau, new LinearEasing());
        animation.Duration = TimeSpan.FromSeconds(1);
        animation.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("RotationAngle", animation);
    }
}
