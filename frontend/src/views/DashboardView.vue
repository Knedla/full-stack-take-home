<script setup lang="ts">
import TransformerTable from '@/features/transformers/TransformerTable.vue'
import VoltagePanel from '@/features/voltage/VoltagePanel.vue'
</script>

<template>
  <v-container>
    <!-- The chart first: a shared link is mostly about the chart. -->
    <h2 class="text-h5 mb-4">Voltage</h2>
    <VoltagePanel />
    <h2 class="text-h5 mt-8 mb-4">Transformers</h2>
    <TransformerTable />
  </v-container>
</template>
