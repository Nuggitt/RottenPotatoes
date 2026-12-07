// Kør som MongoDB-root med make db-users. Ingen applikationsdata ændres.
const databaseName = process.env.MONGO_DATABASE;
const accounts = [
    ["rp_mongo_api", "RP_MONGO_API_PASSWORD", "rp_api"],
    ["rp_mongo_migrator", "RP_MONGO_MIGRATOR_PASSWORD", "rp_migrator"],
    ["rp_mongo_reader", "RP_MONGO_READER_PASSWORD", "read"],
    ["rp_mongo_catalog_reader", "RP_MONGO_CATALOG_READER_PASSWORD", "rp_catalog_reader"],
].map(([user, variable, role]) => {
    const pwd = process.env[variable];
    if (!pwd || !/^[a-zA-Z0-9_]+$/.test(pwd)) {
        throw new Error(`Sæt ${variable} i .env med kun bogstaver, tal og _. Kør derefter make up.`);
    }
    return { user, pwd, roles: [{ role, db: databaseName }] };
});

const username = encodeURIComponent(process.env.MONGO_INITDB_ROOT_USERNAME);
const password = encodeURIComponent(process.env.MONGO_INITDB_ROOT_PASSWORD);
const database = new Mongo(
    `mongodb://${username}:${password}@127.0.0.1:27017/?authSource=admin&directConnection=true`,
).getDB(databaseName);

const privilege = (collection, ...actions) => ({ resource: { db: databaseName, collection }, actions });
const titles = ["movies", "series"];
const views = ["movieRatingOverview", "seriesRatingOverview"];
const indexed = ["users", "ratings", "userActivities"];

const roles = {
    rp_api: [
        ...[...titles, "ratings"].map(name => privilege(name, "find", "insert", "update", "remove")),
        privilege("users", "find", "insert"),
        privilege("userActivities", "find", "insert", "update"),
        privilege("counters", "find", "insert", "update"),
        privilege("movieRatingOverview", "find"),
    ],
    rp_migrator: [
        ...titles.map(name => privilege(name, "find", "insert")),
        ...indexed.map(name => privilege(name, "find", "insert", "createIndex")),
        privilege("counters", "find"), // Kontrol af, at databasen er tom før migrering.
        privilege("", "listCollections"),
        ...views.map(name => privilege(name, "createCollection", "collMod")),
    ],
    rp_catalog_reader: [...titles, ...views].map(name => privilege(name, "find")),
};

for (const [role, privileges] of Object.entries(roles)) {
    if (database.getRole(role)) {
        database.updateRole(role, { privileges, roles: [] });
    } else {
        database.createRole({ role, privileges, roles: [] });
    }
}

for (const { user, ...definition } of accounts) {
    if (database.getUser(user)) {
        database.updateUser(user, definition);
    } else {
        database.createUser({ user, ...definition });
    }
    print(`MongoDB: ${user} oprettet/opdateret på ${databaseName}.`);
}
