# Set up a merchant and store for POS order sync

Support can use this guide to confirm the details needed for a store to sync and check the first order in the portal. The current demo uses GrabFood as the delivery platform and a mock POS. See [Running the demo](demo.md#running-the-demo).

## Merchant and POS key

1. Confirm the merchant's POS customer number. Use the number from the POS, since two merchants can have the same display name.
2. Ask the person responsible for POS credentials to confirm a working key is configured for that customer number. Share the customer number when handing off the check. Keep the key in the credential store and out of chat, order notes, and support messages.

The relay uses the customer number to look up the merchant's key when it sends an order. See [POS customer setup](../architecture/data-model.md#dboposcustomers) and [how the relay authenticates to the POS](../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract).

## Store and platform mapping

1. Confirm the POS store ID for the correct branch. Check that the POS store belongs to the merchant's POS customer number.
2. Confirm the store ID on the delivery platform. For GrabFood, use the outlet ID from the order's `merchantID` field.
3. Ask the person responsible for relay setup to link that platform and store ID to the POS store ID. One merchant can have several POS stores. Match the branch by ID so its orders go to the right POS store.

For example, the demo can map a GrabFood outlet for Kopi Kita Bangsar to its Bangsar POS store. That POS store belongs to the Kopi Kita merchant, and the merchant's customer number determines which key the relay uses. See [setup tables and mapping](../architecture/data-model.md#setup-tables) and [order processing](../adr/order-plane/0003-order-plane.md#6-processing-an-order).

For local testing, the `demo-data` resource supplies the sample merchant and store mappings. The store setup write endpoint described in [ORD-8](../product/prd.md#71-order-plane) is planned. This guide describes what to verify and hand off when setting up a new store.

## Verify the first order

1. With the [local demo running](demo.md#running-the-demo), run `./simulators/demo.ps1 burst 1` from the repository root. It sends one order to a demo outlet.
2. Open **Orders** in the portal. Search for the platform order ID printed by the simulator and check that the merchant and store match the demo outlet.
3. Open its **Journey**. Look for **Synced to the POS** and a POS order number. This confirms that the latest order version reached the POS.

See [the Orders page status definitions](../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md#statuses).

## When an order is waiting for setup

Open the order details and read its reason. The reason tells you which part of setup to check. See the [error catalog](../../shared/ErrorCatalog/catalog.json) for the explanation and who fixes each code.

| Reason code | Check |
|---|---|
| `STORE_NOT_SET_UP` | Check the mapping from the platform's store ID to the correct POS store ID. |
| `POS_KEY_MISSING` | Ask the person responsible for POS credentials to confirm that a key is configured for the merchant's POS customer number. |
| `POS_KEY_REFUSED` | Ask the person responsible for POS credentials to verify or replace the key the POS refused for that customer. |

Check the order again after setup is corrected. A successful order for the store can release its waiting orders. The daily check also retries one waiting order per platform store. See [automatic recovery](../adr/order-plane/0003-order-plane.md#9-automatic-recovery).
