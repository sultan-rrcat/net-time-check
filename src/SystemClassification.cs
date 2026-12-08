namespace NetTimeCheck
{
    /// <summary>
    /// The approximate system type shown in the grid, plus the confidence and
    /// the evidence that produced it. Immutable: the classifier returns a new
    /// instance and the UI only reads it.
    /// </summary>
    public sealed class SystemClassification
    {
        public SystemClassification(string label, Confidence confidence, string evidence)
        {
            Label = label;
            Confidence = confidence;
            Evidence = evidence;
        }

        public string Label { get; }
        public Confidence Confidence { get; }
        public string Evidence { get; }
    }
}
