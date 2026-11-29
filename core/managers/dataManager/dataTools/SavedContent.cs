namespace SilkTouch.Managers.Data
{
    /// <summary>
    /// Generic "does this saved text hold data at all" check, used before deserializing game data.
    /// Rejects what a serializer would happily turn into an empty object: "", "{}", "null", "[]", random text.
    /// Works for any project: a real save always has at least one field (e.g. "version").
    /// </summary>
    public static class SavedContent
    {
        public static bool LooksLikeData(string serialized, out string reason)
        {
            reason = null;
            if (string.IsNullOrWhiteSpace(serialized))
            {
                reason = "the saved content is empty";
                return false;
            }

            string text = serialized.Trim();
            if (text.Length < 2 || text[0] != '{' || text[text.Length - 1] != '}')
            {
                reason = "the saved content is not a JSON object";
                return false;
            }

            string inner = text.Substring(1, text.Length - 2).Trim();
            if (inner.Length == 0)
            {
                reason = "the saved content is an empty JSON object {}";
                return false;
            }
            if (inner[0] != '"')
            {
                reason = "the saved content is not a JSON object with fields";
                return false;
            }

            return true;
        }
    }
}
