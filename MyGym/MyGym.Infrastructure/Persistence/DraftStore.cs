using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Persistence;

public sealed class DraftStore(SqliteDatabase database, IIdentityService identity, DataMode mode) : IWorkoutDraftStore
{
    public Task<WorkoutDraft?> GetAsync(Guid ownerId, CancellationToken ct = default) =>
        ExecuteAsync((db, tx, actor) =>
        {
            var draft = db.Rows(tx, "SELECT body FROM drafts WHERE actor=$actor AND owner=$owner",
                row => WireJson.Read<WorkoutDraft>(row.Text(0)), ("$actor", actor.Person.Id), ("$owner", ownerId)).SingleOrDefault();
            if (draft is not null && mode == DataMode.DemoLocal)
                DemoService.RequireWorkoutOwner(db, tx, actor, ownerId);
            return draft;
        }, ct);

    public Task SaveAsync(WorkoutDraft draft, int? expectedRevision, CancellationToken ct = default) =>
        ExecuteAsync((db, tx, actor) =>
        {
            if (mode == DataMode.DemoLocal)
                DemoService.RequireWorkoutOwner(db, tx, actor, draft.OwnerId);
            Rules.Require(draft.ActorId == actor.Person.Id && draft.Revision == (expectedRevision ?? 0) + 1,
                ErrorCode.Conflict, "DraftChanged");
            var changed = db.Run(tx, expectedRevision.HasValue ? """
                UPDATE drafts SET body=$body,revision=$revision WHERE id=$id AND actor=$actor AND owner=$owner AND revision=$expected
                """ : "INSERT INTO drafts VALUES($id,$actor,$owner,$revision,$body)",
                ("$id", draft.Id), ("$actor", actor.Person.Id), ("$owner", draft.OwnerId),
                ("$revision", draft.Revision), ("$expected", expectedRevision), ("$body", WireJson.Write(draft)));
            Rules.Require(changed == 1, ErrorCode.Conflict, "DraftChanged");
            return changed;
        }, ct);

    public Task RemoveAsync(Guid draftId, int expectedRevision, CancellationToken ct = default) =>
        ExecuteAsync((db, tx, actor) =>
        {
            var changed = db.Run(tx, "DELETE FROM drafts WHERE id=$id AND actor=$actor AND revision=$revision",
                ("$id", draftId), ("$actor", actor.Person.Id), ("$revision", expectedRevision));
            Rules.Require(changed == 1 || db.Count(tx, "SELECT count(*) FROM drafts WHERE id=$id AND actor=$actor",
                ("$id", draftId), ("$actor", actor.Person.Id)) == 0, ErrorCode.Conflict, "DraftChanged");
            return changed;
        }, ct);

    private async Task<T> ExecuteAsync<T>(Func<SqliteConnection, SqliteTransaction, Session, T> action, CancellationToken ct)
    {
        var session = mode != DataMode.DemoLocal ? await identity.GetSessionAsync(ct).ConfigureAwait(false) : null;
        return await database.ExecuteAsync((db, tx) => action(db, tx, mode == DataMode.DemoLocal
            ? DemoService.LocalActor(db, tx)
            : session ?? throw new GymException(ErrorCode.Unauthorized, "SignInRequired")), ct).ConfigureAwait(false);
    }
}
