using System.Data;
using Npgsql;
using NpgsqlTypes;
using SkipMaster.Core;

namespace SkipMaster.HostApp.Services;

internal sealed class PostgresSemesterStore(NpgsqlDataSource dataSource)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var command = dataSource.CreateCommand("""
            create table if not exists semesters (
                id bigint generated always as identity primary key,
                seed integer not null
            );

            create table if not exists teacher_rules (
                semester_id bigint not null references semesters(id),
                subject integer not null check (subject between 0 and 5),
                kind text not null,
                subject_a integer check (subject_a between 0 and 5),
                subject_b integer check (subject_b between 0 and 5),
                primary key (semester_id, subject),
                check (
                    (kind = 'random' and subject_a is null and subject_b is null) or
                    (kind = 'follow' and subject_a is not null and subject_b is null) or
                    (kind = 'xor' and subject_a is not null and subject_b is not null and subject_a <> subject_b)
                )
            );

            create table if not exists simulation_days (
                semester_id bigint not null references semesters(id),
                day integer not null check (day between 1 and 100),
                attended boolean[] not null check (cardinality(attended) = 6),
                asked boolean[] not null check (cardinality(asked) = 6),
                total_pleasure integer not null check (total_pleasure >= 0),
                expelled_on integer check (expelled_on between 0 and 5),
                primary key (semester_id, day)
            );
            """);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<long> CreateAsync(
        int seed, IReadOnlyList<ITeacherRule> rules, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using var semester = new NpgsqlCommand(
            "insert into semesters (seed) values ($1) returning id", connection, transaction);
        semester.Parameters.Add(new() { Value = seed });
        long id = (long)(await semester.ExecuteScalarAsync(cancellationToken))!;

        await using var teacher = new NpgsqlCommand("""
            insert into teacher_rules (semester_id, subject, kind, subject_a, subject_b)
            values ($1, $2, $3, $4, $5)
            """, connection, transaction);
        foreach (var subject in Subjects.All)
        {
            var rule = SavedRule.From(rules[(int)subject]);
            teacher.Parameters.Clear();
            teacher.Parameters.Add(new() { Value = id });
            teacher.Parameters.Add(new() { Value = (int)subject });
            teacher.Parameters.Add(new() { Value = rule.Kind });
            teacher.Parameters.Add(SubjectParameter(rule.A));
            teacher.Parameters.Add(SubjectParameter(rule.B));
            await teacher.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return id;
    }

    public async Task SaveDayAsync(long semesterId, DayOutcome day)
    {
        await using var command = dataSource.CreateCommand("""
            insert into simulation_days (semester_id, day, attended, asked, total_pleasure, expelled_on)
            values ($1, $2, $3, $4, $5, $6)
            """);
        command.Parameters.Add(new() { Value = semesterId });
        command.Parameters.Add(new() { Value = day.Day });
        command.Parameters.Add(new() { Value = day.Attended });
        command.Parameters.Add(new() { Value = day.Asked });
        command.Parameters.Add(new() { Value = day.TotalPleasure });
        command.Parameters.Add(SubjectParameter(day.ExpelledOn));
        await command.ExecuteNonQueryAsync();
    }

    public async Task<SavedSemester?> LoadUnfinishedAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await using var semester = new NpgsqlCommand("""
            select id, seed from semesters
            where not exists (
                select 1 from simulation_days
                where semester_id = semesters.id and (day = $1 or expelled_on is not null)
            )
            order by id desc
            limit 1
            """, connection, transaction);
        semester.Parameters.Add(new() { Value = SemesterSimulator.DefaultDays });

        long id;
        int seed;
        await using (var reader = await semester.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
                return null;

            id = reader.GetInt64(0);
            seed = reader.GetInt32(1);
        }

        var rules = new List<SavedRule>(Subjects.Count);
        await using var teachers = new NpgsqlCommand("""
            select kind, subject_a, subject_b from teacher_rules where semester_id = $1 order by subject
            """, connection, transaction);
        teachers.Parameters.Add(new() { Value = id });
        await using (var reader = await teachers.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                rules.Add(new SavedRule(reader.GetString(0), ReadSubject(reader, 1), ReadSubject(reader, 2)));
        }

        var days = new List<DayOutcome>();
        await using var progress = new NpgsqlCommand("""
            select day, attended, asked, total_pleasure, expelled_on
            from simulation_days where semester_id = $1 order by day
            """, connection, transaction);
        progress.Parameters.Add(new() { Value = id });
        await using (var reader = await progress.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                days.Add(new DayOutcome(reader.GetInt32(0), reader.GetFieldValue<bool[]>(1),
                    reader.GetFieldValue<bool[]>(2), reader.GetInt32(3), ReadSubject(reader, 4)));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new SavedSemester(id, seed, rules, days);
    }

    private static NpgsqlParameter SubjectParameter(Subject? subject) => new()
    {
        NpgsqlDbType = NpgsqlDbType.Integer,
        Value = subject is Subject value ? (int)value : DBNull.Value
    };

    private static Subject? ReadSubject(NpgsqlDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : (Subject)reader.GetInt32(column);
}
