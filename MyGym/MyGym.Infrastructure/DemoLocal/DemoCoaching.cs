using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    private const string LinkQuery = """
        SELECT c.id,t.id,t.name,t.email,u.id,u.name,u.email,c.gym,c.started,c.ended
        FROM coaches c JOIN users t ON t.id=c.trainer JOIN users u ON u.id=c.client
        """;
    private static CoachLink LinkAt(SqliteDataReader r) =>
        new(r.Id(0), PersonAt(r, 1), PersonAt(r, 4), r.Id(7), r.Time(8), r.MaybeTime(9));

    private static CoachLink? CurrentCoach(SqliteConnection db, SqliteTransaction tx, Guid client) =>
        db.Rows(tx, LinkQuery + " WHERE c.client=$client AND c.ended IS NULL", LinkAt,
            ("$client", client)).SingleOrDefault();

    public Task<Person?> FindClientAsync(Guid gymId, string email, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var actor = RequireCoachRole(db, tx, gymId);
            var person = FindPerson(db, tx, email);
            return person is not null && person.Id != actor && Access(db, tx, gymId, person.Id) == AccessStatus.Approved &&
                CurrentCoach(db, tx, person.Id) is null ? person : null;
        }, ct);

    public Task<CoachLink> AssignClientAsync(Guid gymId, Guid clientId, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var trainer = RequireCoachRole(db, tx, gymId);
            RequireAccess(db, tx, gymId, clientId);
            Rules.Require(trainer != clientId && CurrentCoach(db, tx, clientId) is null,
                ErrorCode.Conflict, "ClientAlreadyAssigned");
            var id = Guid.NewGuid();
            db.Run(tx, "INSERT INTO coaches(id,trainer,client,gym,started) VALUES($id,$trainer,$client,$gym,$now)",
                ("$id", id), ("$trainer", trainer), ("$client", clientId), ("$gym", gymId), ("$now", Now));
            Notify(db, tx, clientId, "coach", "Priradenie trénera",
                "Tréner môže viesť tvoje tréningy a čítať aj opravovať tvoju tréningovú históriu naprieč fitkami.",
                gymId, id);
            return CurrentCoach(db, tx, clientId)!;
        }, ct);

    public Task<CoachLink[]> GetCoachingAsync(CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var session = Actor(db, tx);
            RequireWorkoutOwner(db, tx, session, session.Person.Id);
            return db.Rows(tx, LinkQuery + " " + """
                WHERE c.ended IS NULL AND (c.client=$actor OR c.trainer=$actor AND EXISTS(
                    SELECT 1 FROM grants p JOIN gym_access a ON a.gym=p.gym AND a.user_id=p.user_id
                    WHERE p.gym=c.gym AND p.user_id=$actor AND (p.permissions & 1)<>0 AND a.status=2))
                ORDER BY u.name
                """, LinkAt, ("$actor", session.Person.Id));
        }, ct);

    public Task EndAssignmentAsync(Guid assignmentId, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            var link = db.Rows(tx, LinkQuery + " WHERE c.id=$id AND c.ended IS NULL",
                LinkAt, ("$id", assignmentId)).SingleOrDefault() ??
                throw new GymException(ErrorCode.NotFound, "AssignmentNotFound");
            if (actor != link.Trainer.Id && actor != link.Client.Id)
                RequirePermission(db, tx, link.GymId, Permission.AccessApprove);
            db.Run(tx, "UPDATE coaches SET ended=$now,ended_by=$actor WHERE id=$id",
                ("$now", Now), ("$actor", actor), ("$id", assignmentId));
            Notify(db, tx, link.Client.Id, "coach", "Priradenie ukončené", "Tréner už nemá prístup k tréningovým údajom.", link.GymId, link.Id);
            return true;
        }, ct);

    private Guid RequireCoachRole(SqliteConnection db, SqliteTransaction tx, Guid gym)
    {
        var actor = Actor(db, tx).Person.Id;
        RequireAccess(db, tx, gym, actor);
        Rules.Require((Permissions(db, tx, gym, actor) & Permission.Coach) != 0, ErrorCode.Forbidden, "CoachRequired");
        return actor;
    }
}
