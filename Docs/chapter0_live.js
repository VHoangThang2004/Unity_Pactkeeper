// Chapter 0: 12 puzzles + 3 menu scenes. Run ONCE in MongoDB (database GameInventoryDb),
// when the new game server and the new client are ready.
// It changes one document in ChapterConfigs and the saved Chapter 0 progress in StoryProgress.
(function () {
  const cfg = db.ChapterConfigs.findOne({ ChapterId: 0 });
  if (!cfg) { print("STOP: no Chapter 0 in ChapterConfigs. Right database?"); return; }
  if (cfg.Scenes.some(s => s.SceneId >= 13)) { print("STOP: already done, nothing changed."); return; }

  const CUTSCENE = 0, DIALOGUE = 1, BATTLE = 2;
  const scene = (id, type, name, map) => ({
    SceneId: NumberInt(id), Type: NumberInt(type), AutoResume: true, AutoAdvance: true,
    Description: "0." + id + " - " + name, MapId: map || ""
  });
  const battles = ["One Jump", "Once per Instant", "The Price of Acting", "Find the Way", "First Strike", "From Above",
    "Break the Limit", "Exam: The Dummy", "Together", "Push", "The Art of Resting", "Final Exam: One Moment"];
  const scenes = [scene(0, CUTSCENE, "Signing the First Pact")]
    .concat(battles.map((n, i) => scene(i + 1, BATTLE, n, "MD_PVE_C0S" + (i + 1))))
    .concat([scene(13, DIALOGUE, "Sanctum Command Overview"), scene(14, DIALOGUE, "Roster of the Bound"), scene(15, DIALOGUE, "Arming the Vanguard")]);

  // Players: old menu scenes 4, 5, 6 are 13, 14, 15 now. Old battles 1 to 3 start at puzzle 1.
  const now = new Date();
  [[6, 15], [5, 14], [4, 13]].forEach(([from, to]) =>
    print("scene " + from + " -> " + to + ": " + db.StoryProgress.updateMany(
      { ChapterId: 0, SceneId: from }, { $set: { SceneId: NumberInt(to), UpdatedAt: now } }).modifiedCount + " players"));
  print("scenes 1-3 -> 1: " + db.StoryProgress.updateMany(
    { ChapterId: 0, SceneId: { $gte: 1, $lte: 3 } }, { $set: { SceneId: NumberInt(1), IsCompleted: false, UpdatedAt: now } }).modifiedCount + " players");

  // Last, so a script that stops halfway can simply be run again
  print("scene list: " + db.ChapterConfigs.updateOne({ _id: cfg._id }, { $set: { Scenes: scenes } }).modifiedCount + " changed, " + scenes.length + " scenes");
})();
