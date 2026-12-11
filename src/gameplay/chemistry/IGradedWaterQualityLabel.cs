namespace ProbablyOverhaul.Chemistry;

/// <summary>A label with its own grading schedule and declaration to restore when its bottle is emptied.</summary>
public interface IGradedWaterQualityLabel : IWaterQualityLabel
{
    int DefaultDeclaredPurity { get; }
    WaterQualityGrade ResolveGrade(int purity);
}

internal static class WaterLabelReset
{
    internal static void ResetAfterEmpty(this IWaterQualityLabel label) =>
        label.SetLabel(label is IGradedWaterQualityLabel graded ? graded.DefaultDeclaredPurity : 9850, false);
}
