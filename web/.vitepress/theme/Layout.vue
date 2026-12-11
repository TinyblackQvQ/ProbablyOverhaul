<script setup>
import DefaultTheme from 'vitepress/theme'
import HoverCard from './HoverCard.vue'

const { Layout } = DefaultTheme
</script>

<template>
  <Layout>
    <template #layout-bottom>
      <HoverCard />
    </template>
  </Layout>
</template>
