# Reset the data

::: tip In short
Most of the time the seed script is all you need: it empties the shop and fills it with the sample data. This page also
shows how to get a shop that is really empty, how to cancel every admin token, and how to go back to the state of a
fresh download. It explains where each piece of data and each password lives, so that you delete the right one.
:::

## Three places that remember

Suppose you want to open the music shop from zero. Clearing the shelves is the obvious part. But the shop also has a
safe with the keys to the stockroom, and the staff still carry the passes from this morning. Clear the shelves and the
keys still fit. Change the lock and the old keys do not.

The project keeps things in three places as well:

| What | Where it is |
|---|---|
| Products, promotions, tags, and which migrations have run | The Docker volume of MongoDB |
| RabbitMQ's exchanges and its login | The Docker volume of RabbitMQ |
| The admin password, MongoDB's password, the key that signs tokens | Aspire's secret store |

A [volume](https://docs.docker.com/engine/storage/volumes/) is storage that Docker keeps when a container is removed.
The [secret store](https://aspire.dev/reference/cli/commands/aspire-secret/) is a file in your user folder, outside the
repository. `aspire secret path` prints where it is.

Stopping the shop deletes none of this. The next start finds everything as it was.

## Which reset do you need?

| You want | Do this |
|---|---|
| The sample data, fresh | [Run the seed script](#reload-the-sample-data) |
| An empty shop | [Remove MongoDB's volume](#an-empty-shop) |
| Nobody logged in any more | [Change the signing key](#cancel-every-token) |
| The state of a fresh download | [Remove volumes and secrets](#everything-from-zero) |

## Reload the sample data

With the shop running, from the repository root in PowerShell 7:

```powershell
./scripts/Seed-MusicGear.ps1 -AdminPassword "<admin password>"
```

The script deletes every document in `Products`, `Promotions` and `ProductTags`, **your own included**, without asking.
Then it creates twelve products and six promotions through the APIs. It leaves the collections, their indexes and the
record of the migrations alone.

It is also the quickest repair for a sale that is stuck, because the stuck product and its promotion are deleted with
the rest. The new sales need the workers, so start any that you stopped first.
[Load the sample data](/run/seed-data) describes each step and its errors.

## An empty shop

The script always fills the shop again. If you want empty shelves, remove MongoDB's volume:

1. Stop the shop: **Ctrl+C** after `dotnet run` or `aspire run`, or `aspire stop` after `aspire start`. Docker does not
   remove a volume that a container is using.
2. Find the exact name:

   ```sh
   docker volume ls --filter name=productdetails.apphost
   ```

   It looks like `productdetails.apphost-<hash>-mongodb-data`.
3. Remove it. This cannot be undone:

   ```sh
   docker volume rm productdetails.apphost-<hash>-mongodb-data
   ```
4. Start the shop. Aspire makes a new volume, and the migration job creates the collections and indexes again.

You can leave RabbitMQ's volume where it is. The queues of this project are temporary, so no message survives in it, and
the programs create the exchanges if they are missing.

::: details The list shows more than one hash
Aspire builds the `<hash>` from the folder that the AppHost is in. A second copy of the repository in another folder
has volumes of its own, and so does the same copy after you move or rename its folder. The shop then looks empty
although nothing was deleted. Move the folder back and the data is there again.
:::

## Cancel every token

An admin token is valid for an hour, and nothing on the server can take back a single one. You can make all of them
worthless at once by changing the key that signs them:

1. Remove the stored key:

   ```sh
   aspire secret delete Parameters:admin-jwt-signing-key
   ```
2. Stop the shop and start it again. The AppHost creates a new key, stores it and gives it to both APIs.

From then on every older token gets 401. An open Admin area notices at the next change you save and shows the login form.

Changing the **password** does not do this. The password is checked only at login, so a token that exists already keeps
working until its hour is over. Removing the password altogether does stop every token, because both APIs then refuse all
admin requests. [Login](/services/api/login) explains both.

## Everything from zero

This brings back the state of a fresh download. You will need to set an admin password again.

1. Stop the shop.
2. Remove both volumes, with the names from `docker volume ls`:

   ```sh
   docker volume rm productdetails.apphost-<hash>-mongodb-data productdetails.apphost-<hash>-rabbitmq-data
   ```
3. Delete the secrets of this project, from the repository root:

   ```sh
   aspire secret delete Parameters:admin-password
   aspire secret delete Parameters:admin-jwt-signing-key
   aspire secret delete Parameters:mongodb-password
   ```
4. [Set an admin password](/run/aspire) and start the shop.

::: warning Never delete the secrets and keep MongoDB's volume
MongoDB sets its password when it starts with an empty volume, and stores it there. From then on it ignores the one that
Aspire passes in. If you delete the secrets, Aspire makes up a new password, the old volume still expects the old one,
and every program is refused. Either remove the volume too, or put the old value back under
`Parameters:mongodb-password`.
:::

If you only want to change the admin password, do not delete anything. Set the new one over the old one and restart the
shop:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

<div class="deeper">

**Go deeper:** [AppHost and service defaults](/services/apphost) shows where the volumes, passwords and keys are
declared. [Lost messages](/operations/lost-messages) repairs one sale without deleting the others.

</div>
